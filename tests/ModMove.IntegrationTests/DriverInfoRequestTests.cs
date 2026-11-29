using System.Data;
using System.Text.Json;
using ModMove.Application.Common.Exceptions;
using ModMove.Application.Common.Interfaces;
using ModMove.Application.Features.Refunds.Commands.ReplyToDriverInfoRequest;
using ModMove.Application.Features.Refunds.Queries.GetDriverInfoRequestDetail;
using ModMove.Application.Features.Refunds.Queries.GetDriverInfoRequests;
using ModMove.Domain.Entities;
using ModMove.Domain.Enums;
using ModMove.Domain.Exceptions;

namespace ModMove.IntegrationTests;

/// <summary>
/// Driver side of Dispatcher information requests on complaints and incident refunds (UC-DIS-14, GB-43, R-01, DEF-011, B8).
/// </summary>
public class DriverInfoRequestTests
{
    private const string Photo = "https://res.cloudinary.com/demo/image/upload/modmove/drivers/1/ev.jpg";

    private sealed record Setup(
        TestApp App,
        User Driver,
        User OtherDriver,
        User Customer,
        DriverProfile Profile,
        ShippingOrder Order,
        Refund Refund);

    private static Setup Build()
    {
        var driver = User.Create("Nguyễn Văn Tài", "0912000010", "drv10@x.vn", "h:x", UserRole.Driver, emailVerified: true);
        var otherDriver = User.Create("Lê Văn Khác", "0912000011", "drv11@x.vn", "h:x", UserRole.Driver, emailVerified: true);
        var customer = User.Create("Trần Thị Khách", "0909000010", "cus10@x.vn", "h:x", UserRole.Customer, emailVerified: true);
        var app = TestApp.SignedInAs(driver, otherDriver, customer);

        var profile = DriverProfile.Create(driver.Id, Photo, Photo);
        app.DriverProfiles.Add(profile);
        profile.Approve(Vehicle.Create(profile.Id, 1, "51C-888.88", 1000, "200x150x150", Photo, Photo, Photo));

        var order = ShippingOrder.Create(
            "MM20261129001", customer.Id, 1, null,
            "A", 10.77m, 106.70m, "B", 10.84m, 106.78m, "Người Nhận", "0988111222",
            10m, 25, false, 200_000m, 0m, 0m, PaymentMethod.PayOS, null,
            CargoDetail.Create("FURNITURE", 1, 50, 100, 50, 50, [Photo], null), TestApp.Start);
        order.MarkPaid(TestApp.Start);
        order.Accept(profile.Id, driver.Id, TestApp.Start);
        order.ConfirmArrival(driver.Id, TestApp.Start);
        order.ConfirmPickup([Photo, Photo], driver.Id, TestApp.Start);
        order.ApprovePickupEvidence(customer.Id, TestApp.Start);
        order.Deliver(Photo, driver.Id, TestApp.Start);
        app.Orders.Add(order);

        var refund = order.FileComplaint(
            customer.Id, "Hàng bị móp nặng", [Photo, Photo, Photo, Photo, Photo], 100_000m, TestApp.Start, "DAMAGED_CARGO");
        refund.SetPayoutAccount("970436", "Vietcombank", "0123456789", "TRAN THI KHACH", TestApp.Start);
        app.Refunds.Add(refund);

        return new Setup(app, driver, otherDriver, customer, profile, order, refund);
    }

    [Fact]
    public async Task Driver_replies_with_separate_5_photo_quota_strips_signature_and_notifies_dispatchers_GB43_DEF011()
    {
        var s = Build();
        s.Refund.RequestDriverInfo(s.Driver.Id, "Vui lòng gửi ảnh thùng hàng lúc bàn giao");

        // Customer already has 5 photos on s.Refund.EvidenceUrls; driver still gets full 5-photo quota
        await s.App.Sender.Send(new ReplyToDriverInfoRequestCommand(
            s.Refund.Id,
            "  Lúc giao khách đã kiểm tra thùng nguyên vẹn  ",
            [FakeFileStorage.SignedPhoto, Photo, Photo, Photo, Photo]));

        Assert.Equal("Lúc giao khách đã kiểm tra thùng nguyên vẹn", s.Refund.DriverReply);
        Assert.Equal(5, s.Refund.DriverEvidenceUrls!.Count);
        Assert.Equal(FakeFileStorage.PrivatePhoto, s.Refund.DriverEvidenceUrls[0]);
        Assert.Equal(1, s.App.UnitOfWork.Saves);

        var alert = Assert.Single(s.App.Realtime.Sent, m => m.Target == "dispatchers");
        var payload = Assert.IsType<Notification>(alert.Payload);
        Assert.Equal("REFUND_INFO_REPLIED", payload.Type);
        Assert.Contains(s.Order.OrderCode, payload.Title);
    }

    [Fact]
    public async Task Driver_reply_rejects_unasked_wrong_driver_closed_refund_too_many_photos_and_locked_account()
    {
        var s = Build();

        // Not asked yet -> NO_INFO_REQUEST
        var noReq = await Assert.ThrowsAsync<DomainException>(
            () => s.App.Sender.Send(new ReplyToDriverInfoRequestCommand(s.Refund.Id, "Giải trình", null)));
        Assert.Equal("NO_INFO_REQUEST", noReq.Code);

        // Targeted at OtherDriver -> ORDER_NOT_YOURS for Driver
        s.Refund.RequestDriverInfo(s.OtherDriver.Id, "Câu hỏi cho tài xế khác");
        var wrongDriver = await Assert.ThrowsAsync<DomainException>(
            () => s.App.Sender.Send(new ReplyToDriverInfoRequestCommand(s.Refund.Id, "Giải trình hộ", null)));
        Assert.Equal("ORDER_NOT_YOURS", wrongDriver.Code);

        // Targeted at Driver, 3 + 3 = 6 photos -> TOO_MANY_PHOTOS
        s.Refund.RequestDriverInfo(s.Driver.Id, "Câu hỏi cho tài xế");
        await s.App.Sender.Send(new ReplyToDriverInfoRequestCommand(s.Refund.Id, "Lần 1", [Photo, Photo, Photo]));
        s.Refund.RequestDriverInfo(s.Driver.Id, "Bổ sung ảnh");
        var tooMany = await Assert.ThrowsAsync<DomainException>(
            () => s.App.Sender.Send(new ReplyToDriverInfoRequestCommand(s.Refund.Id, "Lần 2", [Photo, Photo, Photo])));
        Assert.Equal("TOO_MANY_PHOTOS", tooMany.Code);

        // Refund withdrawn meanwhile -> 422 BUSINESS_RULE (DomainException with default null Code)
        s.Refund.Withdraw();
        var closedErr = await Assert.ThrowsAsync<DomainException>(
            () => s.App.Sender.Send(new ReplyToDriverInfoRequestCommand(s.Refund.Id, "Muộn", null)));
        Assert.Null(closedErr.Code);

        // Locked driver -> 403 ACCOUNT_INACTIVE
        s.Driver.ChangeStatus(AccountStatus.Locked);
        var inactive = await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => s.App.Sender.Send(new ReplyToDriverInfoRequestCommand(s.Refund.Id, "Bị khóa", null)));
        Assert.Equal("ACCOUNT_INACTIVE", inactive.Code);
    }

    [Fact]
    public async Task GetDriverInfoRequests_and_Detail_isolate_customer_privacy_sign_photos_and_enforce_ownership_R01_GB43()
    {
        var s = Build();
        var recordedSql = new List<string>();
        var created = new DateTime(2026, 11, 29, 8, 0, 0, DateTimeKind.Unspecified);

        s.App.Sql.CustomQuery = (text, parameters) =>
        {
            recordedSql.Add(text);
            if (text.Contains("FROM users"))
                return FakeSql.Row(("AccountStatus", "Active"), ("DriverProfileId", s.Profile.Id), ("ApprovalStatus", "Approved"));

            if (text.Contains("COUNT(*) OVER()"))
            {
                return FakeSql.Row(
                    ("RefundId", s.Refund.Id),
                    ("OrderId", s.Order.Id),
                    ("OrderCode", s.Order.OrderCode),
                    ("SourceType", "Complaint"),
                    ("RefundStatus", "Requested"),
                    ("Question", "Vui lòng chụp biên bản giao nhận"),
                    ("WaitingForYourReply", true),
                    ("CreatedAt", created),
                    ("TotalCount", 1));
            }

            if (parameters.TryGetValue("RefundId", out var rid) && Equals(rid, s.Refund.Id))
            {
                return FakeSql.Row(
                    ("RefundId", s.Refund.Id),
                    ("OrderId", s.Order.Id),
                    ("OrderCode", s.Order.OrderCode),
                    ("OrderStatus", "Delivered"),
                    ("SourceType", "Complaint"),
                    ("RefundStatus", "Requested"),
                    ("Question", "Vui lòng chụp biên bản giao nhận"),
                    ("WaitingForYourReply", true),
                    ("DriverEvidenceUrlsJson", FakeFileStorage.MixedPhotosJson),
                    ("PickupPhotoUrlsJson", FakeFileStorage.MixedPhotosJson),
                    ("DeliveryPhotoUrl", FakeFileStorage.PrivatePhoto),
                    ("CreatedAt", created));
            }

            return new DataTable();
        };

        var list = await s.App.Sender.Send(new GetDriverInfoRequestsQuery(1, 20));
        var item = Assert.Single(list.Items);
        Assert.Equal(s.Refund.Id, item.RefundId);
        Assert.Equal("Vui lòng chụp biên bản giao nhận", item.Question);
        Assert.True(item.WaitingForYourReply);

        var detail = await s.App.Sender.Send(new GetDriverInfoRequestDetailQuery(s.Refund.Id));
        Assert.Equal(s.Order.OrderCode, detail.OrderCode);
        Assert.Equal(FakeFileStorage.MixedPhotosViewed, detail.DriverEvidenceUrls);
        Assert.Equal(FakeFileStorage.MixedPhotosViewed, detail.PickupPhotoUrls);
        Assert.Equal(FakeFileStorage.SignedPhoto, detail.DeliveryPhotoUrl);

        // Another driver's or non-existent request -> 404 NOT_FOUND
        await Assert.ThrowsAsync<NotFoundException>(
            () => s.App.Sender.Send(new GetDriverInfoRequestDetailQuery(999)));

        // Privacy audit (R-01 & GB-43): neither SQL nor JSON may contain payout account, amounts, or customer complaint details
        var refundQueries = recordedSql.Where(q => q.Contains("FROM refunds", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.Equal(3, refundQueries.Count);
        foreach (var sql in refundQueries)
        {
            Assert.DoesNotContain("payout_", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("requested_amount", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("proposed_amount", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("proposal_reason", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("customer_reply", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("r.info_request_note", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("r.evidence_urls", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("r.reason", sql, StringComparison.OrdinalIgnoreCase);
        }

        var listJson = JsonSerializer.Serialize(list, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var detailJson = JsonSerializer.Serialize(detail, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        foreach (var json in new[] { listJson, detailJson })
        {
            Assert.DoesNotContain("payout", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("requestedAmount", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("proposedAmount", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("proposalReason", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("customerReply", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("infoRequestNote", json, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Locked_driver_cannot_read_refund_info_requests_B8()
    {
        var s = Build();
        s.App.Sql.CustomQuery = (_, _) => FakeSql.Row(("AccountStatus", "Locked"));

        var listErr = await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => s.App.Sender.Send(new GetDriverInfoRequestsQuery()));
        Assert.Equal("ACCOUNT_INACTIVE", listErr.Code);

        var detailErr = await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => s.App.Sender.Send(new GetDriverInfoRequestDetailQuery(1)));
        Assert.Equal("ACCOUNT_INACTIVE", detailErr.Code);
    }
}
