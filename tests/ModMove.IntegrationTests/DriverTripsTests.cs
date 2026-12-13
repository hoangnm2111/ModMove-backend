using System.Data;
using ModMove.Application.Common.Exceptions;
using ModMove.Application.Common.Interfaces;
using ModMove.Application.Features.Orders.Queries.GetMyOrders;
using ModMove.Application.Features.Trips.Commands.CollectCash;
using ModMove.Application.Features.Trips.Commands.ConfirmArrival;
using ModMove.Application.Features.Trips.Commands.ConfirmPickup;
using ModMove.Application.Features.Trips.Commands.DeliverTrip;
using ModMove.Application.Features.Trips.Commands.NotifyArrivalAtDropoff;
using ModMove.Application.Features.Trips.Commands.UploadDriverImage;
using ModMove.Application.Features.Trips.Queries.GetDriverTripDetail;
using ModMove.Application.Features.Trips.Queries.GetDriverTrips;
using ModMove.Domain.Entities;
using ModMove.Domain.Enums;
using ModMove.Domain.Exceptions;

namespace ModMove.IntegrationTests;

/// <summary>
/// Driver uploads + trip lifecycle: UC-DRV-11..17, GB-06, GB-11, GB-12, DECISIONS 2.7, 6.1, 6.2, 6.3, 7.2, 8.3, B12.
/// </summary>
public class DriverTripsTests
{
    private const string Photo1 = "https://res.cloudinary.com/demo/image/upload/modmove/drivers/1/1.jpg";
    private const string Photo2 = "https://res.cloudinary.com/demo/image/upload/modmove/drivers/1/2.jpg";
    private const string PodPhoto = "https://res.cloudinary.com/demo/image/upload/modmove/drivers/1/pod.jpg";
    private static readonly byte[] JpgBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];

    private sealed class Setup
    {
        public TestApp App { get; }
        public User Driver { get; }
        public User OtherDriver { get; }
        public User Customer { get; }
        public DriverProfile Profile { get; }
        public DriverProfile OtherProfile { get; }

        public Setup(AccountStatus accountStatus = AccountStatus.Active, bool approved = true)
        {
            Driver = User.Create("Nguyễn Văn Tài", "0912000001", "driver@x.vn", "h:x", UserRole.Driver, emailVerified: true);
            Driver.ChangeStatus(accountStatus);
            OtherDriver = User.Create("Trần Văn Khác", "0912000002", "other@x.vn", "h:x", UserRole.Driver, emailVerified: true);
            Customer = User.Create("Lê Thị Khách", "0909000001", "customer@x.vn", "h:x", UserRole.Customer, emailVerified: true);
            Customer.SetFcmToken("fcm-customer-1");

            App = TestApp.SignedInAs(Driver, OtherDriver, Customer);

            Profile = DriverProfile.Create(Driver.Id, Photo1, Photo2);
            App.DriverProfiles.Add(Profile);
            if (approved)
                Profile.Approve(Vehicle.Create(Profile.Id, 1, "51C-123.45", 1000, "200x150x150", Photo1, Photo1, Photo1));

            OtherProfile = DriverProfile.Create(OtherDriver.Id, Photo1, Photo2);
            App.DriverProfiles.Add(OtherProfile);
            OtherProfile.Approve(Vehicle.Create(OtherProfile.Id, 1, "51C-999.99", 1000, "200x150x150", Photo1, Photo1, Photo1));

            App.Settings.Add(PlatformSetting.Create(SettingKeys.CommissionRate, "0.10", TestApp.Start));
        }

        public ShippingOrder AcceptedOrder(
            PaymentMethod method = PaymentMethod.PayOS,
            PayerRole? payer = null,
            long? driverProfileId = null)
        {
            var order = ShippingOrder.Create(
                "MM20261108001", Customer.Id, vehicleTypeId: 1, couponId: null,
                "12 Nguyễn Huệ, Q1", 10.77m, 106.70m, "45 Lê Văn Việt, Thủ Đức", 10.84m, 106.78m,
                "Người Nhận", "0988777666", 12.5m, 35, hasLoadingService: true,
                distanceFee: 200_000m, serviceFee: 50_000m, discountAmount: 20_000m,
                method, method == PaymentMethod.Cash ? (payer ?? PayerRole.Sender) : null,
                CargoDetail.Create("FURNITURE", 2, 80, 120, 60, 60, [Photo1], "Hàng dễ vỡ"),
                TestApp.Start);
            if (method == PaymentMethod.PayOS)
                order.MarkPaid(TestApp.Start);

            order.Accept(driverProfileId ?? Profile.Id, Driver.Id, TestApp.Start);
            App.Orders.Add(order);
            return order;
        }
    }

    [Fact]
    public async Task Driver_uploads_jpg_into_driver_folder_and_rejects_spoofed_file_GB06()
    {
        var s = new Setup();

        var uploaded = await s.App.Sender.Send(
            new UploadDriverImageCommand(new MemoryStream(JpgBytes), "pickup.jpg", "image/jpeg", JpgBytes.Length));

        Assert.StartsWith("https://res.cloudinary.com/demo/image/authenticated/", uploaded.Url);
        Assert.EndsWith("?signed=10min", uploaded.Url); // DEF-011: the app shows the thumbnail through this link
        Assert.Equal($"modmove/drivers/{s.Driver.Id}", s.App.Files.UploadedPrivate.Single().Folder);
        Assert.Empty(s.App.Files.Uploaded);

        await Assert.ThrowsAsync<ValidationException>(() => s.App.Sender.Send(
            new UploadDriverImageCommand(new MemoryStream([0x4D, 0x5A, 0x90, 0x00]), "bad.jpg", "image/jpeg", 4)));
    }

    [Fact]
    public async Task An_onboarding_document_is_stored_private_in_its_own_folder_NFR_2_3()
    {
        var s = new Setup();

        var uploaded = await s.App.Sender.Send(new UploadDriverImageCommand(
            new MemoryStream(JpgBytes), "cccd.jpg", "image/jpeg", JpgBytes.Length, DriverUploadPurpose.Document));

        Assert.Contains("/image/authenticated/", uploaded.Url);
        Assert.DoesNotContain("?signed", uploaded.Url); // documents keep their behaviour: the URL only identifies the photo
        Assert.Equal($"modmove/drivers/{s.Driver.Id}/documents", s.App.Files.UploadedPrivate.Single().Folder);
        Assert.Empty(s.App.Files.Uploaded);
        Assert.True(s.App.Files.IsOwnedUrl(uploaded.Url)); // still accepted by submit / resubmit
    }

    [Fact]
    public async Task ConfirmArrival_transitions_to_Arrived_and_notifies_customer_and_order_group_DRV12()
    {
        var s = new Setup();
        var order = s.AcceptedOrder();

        await s.App.Sender.Send(new ConfirmArrivalCommand(order.Id));

        Assert.Equal(OrderStatus.Arrived, order.OrderStatus);
        Assert.Equal(1, s.App.UnitOfWork.Saves);

        // B12: OrderStatusChanged sent to both order-{id} group and driver's user channel
        Assert.Contains(s.App.Realtime.Sent, m => m.Target == "order" && m.Id == order.Id.ToString() && m.EventName == RealtimeEvents.OrderStatusChanged);
        Assert.Contains(s.App.Realtime.Sent, m => m.Target == "user" && m.Id == s.Driver.Id.ToString() && m.EventName == RealtimeEvents.OrderStatusChanged);

        // 8.3: Customer notified via SignalR + FCM
        var customerNotif = Assert.Single(s.App.Realtime.Sent, m => m.Target == "user" && m.Id == s.Customer.Id.ToString() && m.EventName == RealtimeEvents.NotificationReceived);
        Assert.Equal("DRIVER_ARRIVED", Assert.IsType<Notification>(customerNotif.Payload).Type);
        Assert.Single(s.App.Push.Sent);
    }

    [Fact]
    public async Task ConfirmArrival_refuses_other_drivers_order_or_unapproved_driver()
    {
        var s = new Setup();
        var otherOrder = s.AcceptedOrder(driverProfileId: s.OtherProfile.Id);

        var notYours = await Assert.ThrowsAsync<DomainException>(() => s.App.Sender.Send(new ConfirmArrivalCommand(otherOrder.Id)));
        Assert.Equal("ORDER_NOT_YOURS", notYours.Code);

        var unapproved = new Setup(approved: false);
        var order2 = unapproved.AcceptedOrder();
        var notApproved = await Assert.ThrowsAsync<DomainException>(() => unapproved.App.Sender.Send(new ConfirmArrivalCommand(order2.Id)));
        Assert.Equal("DRIVER_NOT_APPROVED", notApproved.Code);
    }

    [Fact]
    public async Task ConfirmPickup_stores_the_unsigned_url_of_a_signed_photo_DEF011()
    {
        var s = new Setup();
        var order = s.AcceptedOrder();
        order.ConfirmArrival(s.Driver.Id, TestApp.Start);

        await s.App.Sender.Send(new ConfirmPickupCommand(order.Id, [FakeFileStorage.SignedPhoto, Photo2]));

        Assert.Equal([FakeFileStorage.PrivatePhoto, Photo2], order.Proof!.PickupPhotoUrls!);
    }

    [Fact]
    public async Task DeliverTrip_stores_the_unsigned_url_of_a_signed_photo_DEF011()
    {
        var s = new Setup();
        var order = s.AcceptedOrder();
        order.ConfirmArrival(s.Driver.Id, TestApp.Start);
        order.ConfirmPickup([Photo1, Photo2], s.Driver.Id, TestApp.Start);

        await s.App.Sender.Send(new DeliverTripCommand(order.Id, FakeFileStorage.SignedPhoto));

        Assert.Equal(FakeFileStorage.PrivatePhoto, order.Proof!.DeliveryPhotoUrl);
    }

    [Fact]
    public async Task ConfirmPickup_with_fewer_than_two_photos_is_refused_GB11_6_3()
    {
        var s = new Setup();
        var order = s.AcceptedOrder();
        order.ConfirmArrival(s.Driver.Id, TestApp.Start);

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            s.App.Sender.Send(new ConfirmPickupCommand(order.Id, [Photo1])));

        Assert.Equal("PICKUP_PHOTOS_REQUIRED", error.Code);
        Assert.Equal(OrderStatus.Arrived, order.OrderStatus);
        Assert.Equal(0, s.App.UnitOfWork.Saves);
    }

    [Fact]
    public async Task ConfirmPickup_with_more_than_five_photos_is_TOO_MANY_PHOTOS_DRV13_6_3()
    {
        var s = new Setup();
        var order = s.AcceptedOrder();
        order.ConfirmArrival(s.Driver.Id, TestApp.Start);

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            s.App.Sender.Send(new ConfirmPickupCommand(order.Id, [Photo1, Photo2, Photo1, Photo2, Photo1, Photo2])));

        Assert.Equal("TOO_MANY_PHOTOS", error.Code);
        Assert.Equal(OrderStatus.Arrived, order.OrderStatus);
        Assert.Equal(0, s.App.UnitOfWork.Saves);
    }

    [Fact]
    public async Task ConfirmPickup_records_photos_and_goes_straight_to_InTransit_DRV13_6_3()
    {
        var s = new Setup();
        var order = s.AcceptedOrder();
        order.ConfirmArrival(s.Driver.Id, TestApp.Start);

        await s.App.Sender.Send(new ConfirmPickupCommand(order.Id, [Photo1, Photo2]));

        Assert.Equal(OrderStatus.InTransit, order.OrderStatus);
        Assert.Equal(ProofStatus.Verified, order.Proof!.ProofStatus);
        Assert.Equal([Photo1, Photo2], order.Proof.PickupPhotoUrls);
        Assert.DoesNotContain(s.App.Realtime.Sent, m => m.EventName == RealtimeEvents.NotificationReceived && m.Id == s.Customer.Id.ToString()
            && ((Notification)m.Payload).Type == "PICKUP_PHOTOS_TO_REVIEW");
    }

    [Fact]
    public async Task Cash_order_delivery_supports_both_two_step_CollectCash_and_inline_CashCollected_DRV16_DRV17()
    {
        // Case 1: Receiver cash order without collecting cash first -> 422 CASH_NOT_COLLECTED; after arrive-dropoff, inline CashCollected = true with dropoff coordinates succeeds
        var s1 = new Setup();
        var receiverCashOrder = s1.AcceptedOrder(PaymentMethod.Cash, PayerRole.Receiver);
        receiverCashOrder.ConfirmArrival(s1.Driver.Id, TestApp.Start);
        receiverCashOrder.ConfirmPickup([Photo1, Photo2], s1.Driver.Id, TestApp.Start);

        var missingCash = await Assert.ThrowsAsync<DomainException>(() =>
            s1.App.Sender.Send(new DeliverTripCommand(receiverCashOrder.Id, PodPhoto, CashCollected: false)));
        Assert.Equal("CASH_NOT_COLLECTED", missingCash.Code);
        Assert.Equal(OrderStatus.InTransit, receiverCashOrder.OrderStatus);

        // Must arrive at dropoff before collecting cash; the server does not check the distance (GB-51)
        await s1.App.Sender.Send(new NotifyArrivalAtDropoffCommand(receiverCashOrder.Id));
        Assert.NotNull(receiverCashOrder.ArrivedAtDropoffAt);

        // Far from the drop-off point: still accepted, without coordinates either.
        await s1.App.Sender.Send(new DeliverTripCommand(receiverCashOrder.Id, PodPhoto, CashCollected: true));

        Assert.Equal(OrderStatus.Delivered, receiverCashOrder.OrderStatus);
        Assert.Equal(PaymentStatus.Paid, receiverCashOrder.PaymentStatus);
        var cashTx1 = Assert.Single(s1.App.Payments.Items);
        Assert.Equal((PaymentMethod.Cash, (PayerRole?)PayerRole.Receiver, 230_000m, PaymentTransactionStatus.Paid),
            (cashTx1.PaymentMethod, cashTx1.PayerRole, cashTx1.Amount, cashTx1.TransactionStatus));
        Assert.Contains(s1.App.Realtime.Sent, m =>
            m.Target == "user" && m.Id == s1.Customer.Id.ToString() &&
            m.EventName == RealtimeEvents.NotificationReceived &&
            ((Notification)m.Payload).Type == "ORDER_DELIVERED");

        // Case 2: Sender cash order collected at Arrived within 500 m via CollectCashCommand, duplicate rejected, then delivered with CashCollected = false
        var s2 = new Setup();
        var senderCashOrder = s2.AcceptedOrder(PaymentMethod.Cash, PayerRole.Sender);
        senderCashOrder.ConfirmArrival(s2.Driver.Id, TestApp.Start);

        await s2.App.Sender.Send(new CollectCashCommand(senderCashOrder.Id, senderCashOrder.PickupLatitude, senderCashOrder.PickupLongitude));
        Assert.Equal(PaymentStatus.Paid, senderCashOrder.PaymentStatus);
        Assert.Single(s2.App.Payments.Items);

        var duplicate = await Assert.ThrowsAsync<DomainException>(() =>
            s2.App.Sender.Send(new CollectCashCommand(senderCashOrder.Id, senderCashOrder.PickupLatitude, senderCashOrder.PickupLongitude)));
        Assert.Equal("ORDER_ALREADY_PAID", duplicate.Code);
        Assert.Single(s2.App.Payments.Items);

        senderCashOrder.ConfirmPickup([Photo1, Photo2], s2.Driver.Id, TestApp.Start);

        await s2.App.Sender.Send(new DeliverTripCommand(senderCashOrder.Id, PodPhoto));
        Assert.Equal(OrderStatus.Delivered, senderCashOrder.OrderStatus);
        Assert.Equal(PodPhoto, senderCashOrder.Proof!.DeliveryPhotoUrl);

        // Case 3: Zero-fare cash order (100% coupon discount) delivers cleanly and marks Paid
        var s3 = new Setup();
        var zeroCashOrder = ShippingOrder.Create(
            "MM20261108099", s3.Customer.Id, vehicleTypeId: 1, couponId: 1,
            "12 Nguyễn Huệ, Q1", 10.77m, 106.70m, "45 Lê Văn Việt, Thủ Đức", 10.84m, 106.78m,
            "Người Nhận", "0988777666", 5m, 15, hasLoadingService: false,
            distanceFee: 100_000m, serviceFee: 0m, discountAmount: 100_000m,
            PaymentMethod.Cash, PayerRole.Receiver,
            CargoDetail.Create("FURNITURE", 1, 20, 50, 50, 50, [Photo1], null),
            TestApp.Start);
        zeroCashOrder.Accept(s3.Profile.Id, s3.Driver.Id, TestApp.Start);
        s3.App.Orders.Add(zeroCashOrder);
        zeroCashOrder.ConfirmArrival(s3.Driver.Id, TestApp.Start);
        zeroCashOrder.ConfirmPickup([Photo1, Photo2], s3.Driver.Id, TestApp.Start);

        await s3.App.Sender.Send(new DeliverTripCommand(zeroCashOrder.Id, PodPhoto));
        Assert.Equal(OrderStatus.Delivered, zeroCashOrder.OrderStatus);
        Assert.Equal(PaymentStatus.Paid, zeroCashOrder.PaymentStatus);
    }

    [Fact]
    public async Task NotifyArrivalAtDropoff_notifies_customer_without_changing_InTransit_status_DRV15()
    {
        var s = new Setup();
        var order = s.AcceptedOrder();

        // Cannot notify drop-off arrival before InTransit
        await Assert.ThrowsAsync<DomainException>(() => s.App.Sender.Send(new NotifyArrivalAtDropoffCommand(order.Id)));

        order.ConfirmArrival(s.Driver.Id, TestApp.Start);
        order.ConfirmPickup([Photo1, Photo2], s.Driver.Id, TestApp.Start);
        s.App.Realtime.Sent.Clear();
        s.App.Push.Sent.Clear();

        await s.App.Sender.Send(new NotifyArrivalAtDropoffCommand(order.Id));

        Assert.Equal(OrderStatus.InTransit, order.OrderStatus);
        Assert.DoesNotContain(s.App.Realtime.Sent, m => m.EventName == RealtimeEvents.OrderStatusChanged);
        var notif = Assert.Single(s.App.Realtime.Sent, m => m.Target == "user" && m.Id == s.Customer.Id.ToString() && m.EventName == RealtimeEvents.NotificationReceived);
        Assert.Equal("DRIVER_ARRIVED_DROPOFF", Assert.IsType<Notification>(notif.Payload).Type);
        Assert.Single(s.App.Push.Sent);

        // Other driver's order -> ORDER_NOT_YOURS
        var otherOrder = s.AcceptedOrder(driverProfileId: s.OtherProfile.Id);
        var notYours = await Assert.ThrowsAsync<DomainException>(() => s.App.Sender.Send(new NotifyArrivalAtDropoffCommand(otherOrder.Id)));
        Assert.Equal("ORDER_NOT_YOURS", notYours.Code);
    }

    [Fact]
    public async Task Driver_can_query_trip_list_and_trip_detail_with_handover_point_and_masked_customer_incident()
    {
        var s = new Setup();

        // 1. GetDriverTripsQuery
        s.App.Sql.Results.Enqueue(DriverContextTable(s.Profile.Id));
        s.App.Sql.ScalarResult = 1;
        var listTable = new DataTable();
        listTable.Columns.Add("Id", typeof(long));
        listTable.Columns.Add("OrderCode", typeof(string));
        listTable.Columns.Add("OrderStatus", typeof(string));
        listTable.Columns.Add("PickupAddress", typeof(string));
        listTable.Columns.Add("DropoffAddress", typeof(string));
        listTable.Columns.Add("VehicleTypeName", typeof(string));
        listTable.Columns.Add("EstimatedDistanceKm", typeof(decimal));
        listTable.Columns.Add("EstimatedDurationMin", typeof(int));
        listTable.Columns.Add("HasLoadingService", typeof(bool));
        listTable.Columns.Add("TotalFee", typeof(decimal));
        listTable.Columns.Add("CommissionAmount", typeof(decimal));
        listTable.Columns.Add("PaymentMethod", typeof(string));
        listTable.Columns.Add("PayerRole", typeof(string));
        listTable.Columns.Add("PaymentStatus", typeof(string));
        listTable.Columns.Add("CustomerName", typeof(string));
        listTable.Columns.Add("CustomerPhone", typeof(string));
        listTable.Columns.Add("ReceiverName", typeof(string));
        listTable.Columns.Add("ReceiverPhone", typeof(string));
        listTable.Columns.Add("CreatedAt", typeof(DateTime));
        listTable.Columns.Add("DeliveredAt", typeof(DateTime));
        listTable.Columns.Add("CompletedAt", typeof(DateTime));
        listTable.Rows.Add(
            55L, "MM20261108055", "Accepted", "Điểm lấy A", "Điểm giao B", "Xe tải 1 tấn",
            10.5m, 25, true, 200_000m, DBNull.Value, "Cash", "Receiver", "Unpaid",
            "Lê Thị Khách", "0909000001", "Người Nhận", "0988777666",
            TestApp.Start.UtcDateTime, DBNull.Value, DBNull.Value);
        s.App.Sql.Results.Enqueue(listTable);

        var list = await s.App.Sender.Send(new GetDriverTripsQuery(Page: 1, PageSize: 20, View: OrderView.Active));
        var summary = Assert.Single(list.Items);
        Assert.Equal((55L, 20_000m, 180_000m), (summary.Id, summary.CommissionAmount, summary.DriverEarning));

        // 2. GetActiveDriverTripQuery (reassigned order at Accepted with Proof -> returns HandoverPoint!)
        s.App.Sql.Results.Enqueue(DriverContextTable(s.Profile.Id));
        var activeIdTable = new DataTable();
        activeIdTable.Columns.Add("id", typeof(long));
        activeIdTable.Rows.Add(55L);
        s.App.Sql.Results.Enqueue(activeIdTable);

        var orderTable = new DataTable();
        orderTable.Columns.Add("Id", typeof(long));
        orderTable.Columns.Add("OrderCode", typeof(string));
        orderTable.Columns.Add("OrderStatus", typeof(string));
        orderTable.Columns.Add("PickupAddress", typeof(string));
        orderTable.Columns.Add("PickupLatitude", typeof(decimal));
        orderTable.Columns.Add("PickupLongitude", typeof(decimal));
        orderTable.Columns.Add("DropoffAddress", typeof(string));
        orderTable.Columns.Add("DropoffLatitude", typeof(decimal));
        orderTable.Columns.Add("DropoffLongitude", typeof(decimal));
        orderTable.Columns.Add("VehicleTypeName", typeof(string));
        orderTable.Columns.Add("EstimatedDistanceKm", typeof(decimal));
        orderTable.Columns.Add("EstimatedDurationMin", typeof(int));
        orderTable.Columns.Add("HasLoadingService", typeof(bool));
        orderTable.Columns.Add("CustomerName", typeof(string));
        orderTable.Columns.Add("CustomerPhone", typeof(string));
        orderTable.Columns.Add("ReceiverName", typeof(string));
        orderTable.Columns.Add("ReceiverPhone", typeof(string));
        orderTable.Columns.Add("DistanceFee", typeof(decimal));
        orderTable.Columns.Add("ServiceFee", typeof(decimal));
        orderTable.Columns.Add("DiscountAmount", typeof(decimal));
        orderTable.Columns.Add("TotalFee", typeof(decimal));
        orderTable.Columns.Add("CommissionRate", typeof(decimal));
        orderTable.Columns.Add("CommissionAmount", typeof(decimal));
        orderTable.Columns.Add("PaymentMethod", typeof(string));
        orderTable.Columns.Add("PayerRole", typeof(string));
        orderTable.Columns.Add("PaymentStatus", typeof(string));
        orderTable.Columns.Add("CreatedAt", typeof(DateTime));
        orderTable.Columns.Add("AcceptedAt", typeof(DateTime));
        orderTable.Columns.Add("PaidAt", typeof(DateTime));
        orderTable.Columns.Add("DeliveredAt", typeof(DateTime));
        orderTable.Columns.Add("CompletedAt", typeof(DateTime));
        orderTable.Columns.Add("CancellationReason", typeof(string));
        orderTable.Columns.Add("RatingStars", typeof(int));
        orderTable.Columns.Add("ReviewComment", typeof(string));
        orderTable.Columns.Add("RatedAt", typeof(DateTime));
        orderTable.Rows.Add(
            55L, "MM20261108055", "Accepted", "Điểm lấy A", 10.77m, 106.70m, "Điểm giao B", 10.84m, 106.78m,
            "Xe tải 1 tấn", 10.5m, 25, true, "Lê Thị Khách", "0909000001", "Người Nhận", "0988777666",
            180_000m, 40_000m, 20_000m, 200_000m, DBNull.Value, DBNull.Value, "Cash", "Receiver", "Unpaid",
            TestApp.Start.UtcDateTime, TestApp.Start.UtcDateTime, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value,
            DBNull.Value, DBNull.Value, DBNull.Value);
        // Người gửi và ghi chú hai điểm (đơn đặt sau khi có các trường này).
        foreach (var column in new[] { "SenderName", "SenderPhone", "PickupNote", "DropoffNote" })
            orderTable.Columns.Add(column, typeof(string));
        orderTable.Rows[0]["SenderName"] = "Chị Hoa";
        orderTable.Rows[0]["SenderPhone"] = "0987654321";
        orderTable.Rows[0]["PickupNote"] = "Cửa hầm B1";
        orderTable.Rows[0]["DropoffNote"] = "Gọi trước 15 phút";
        s.App.Sql.Results.Enqueue(orderTable);

        var cargoTable = new DataTable();
        cargoTable.Columns.Add("CargoType", typeof(string));
        cargoTable.Columns.Add("CargoTypeName", typeof(string));
        cargoTable.Columns.Add("Quantity", typeof(int));
        cargoTable.Columns.Add("WeightKg", typeof(decimal));
        cargoTable.Columns.Add("LengthCm", typeof(int));
        cargoTable.Columns.Add("WidthCm", typeof(int));
        cargoTable.Columns.Add("HeightCm", typeof(int));
        cargoTable.Columns.Add("PhotoUrls", typeof(string));
        cargoTable.Columns.Add("SpecialNotes", typeof(string));
        cargoTable.Rows.Add("FURNITURE", "Đồ nội thất", 2, 80m, 120, 60, 60, "[\"https://res.cloudinary.com/demo/a.jpg\"]", null);
        s.App.Sql.Results.Enqueue(cargoTable);

        var proofTable = new DataTable();
        proofTable.Columns.Add("PickupPhotoUrls", typeof(string));
        proofTable.Columns.Add("ProofStatus", typeof(string));
        proofTable.Columns.Add("PickupSubmissionCount", typeof(int));
        proofTable.Columns.Add("RejectionReason", typeof(string));
        proofTable.Columns.Add("DeliveryPhotoUrl", typeof(string));
        proofTable.Columns.Add("DeliveryCompletionTime", typeof(DateTime));
        proofTable.Rows.Add("[\"https://res.cloudinary.com/demo/old1.jpg\"]", "Verified", 0, null, null, DBNull.Value);
        s.App.Sql.Results.Enqueue(proofTable);

        var historyTable = new DataTable();
        historyTable.Columns.Add("FromStatus", typeof(string));
        historyTable.Columns.Add("ToStatus", typeof(string));
        historyTable.Columns.Add("ChangedByRole", typeof(string));
        historyTable.Columns.Add("Note", typeof(string));
        historyTable.Columns.Add("ChangedAt", typeof(DateTime));
        historyTable.Rows.Add("InTransit", "Accepted", "Dispatcher", "Đổi tài xế do xe hỏng", TestApp.Start.UtcDateTime);
        s.App.Sql.Results.Enqueue(historyTable);

        var incidentsTable = new DataTable();
        incidentsTable.Columns.Add("Id", typeof(long));
        incidentsTable.Columns.Add("IncidentType", typeof(string));
        incidentsTable.Columns.Add("Description", typeof(string));
        incidentsTable.Columns.Add("PhotoUrls", typeof(string));
        incidentsTable.Columns.Add("ReportedBy", typeof(long));
        incidentsTable.Columns.Add("ResolutionStatus", typeof(string));
        incidentsTable.Columns.Add("ResolutionDecision", typeof(string));
        incidentsTable.Columns.Add("ResolutionNote", typeof(string));
        incidentsTable.Columns.Add("CreatedAt", typeof(DateTime));
        incidentsTable.Columns.Add("ResolvedAt", typeof(DateTime));
        // Customer-reported incident: its raw description must be masked for the driver!
        incidentsTable.Rows.Add(
            7L, "Other", "Tài xế chạy ẩu quá!", "[\"https://res.cloudinary.com/demo/secret.jpg\"]",
            s.Customer.Id, "Open", null, null, TestApp.Start.UtcDateTime, DBNull.Value);
        s.App.Sql.Results.Enqueue(incidentsTable);

        var handoverTable = new DataTable();
        handoverTable.Columns.Add("Latitude", typeof(decimal));
        handoverTable.Columns.Add("Longitude", typeof(decimal));
        handoverTable.Rows.Add(10.8012m, 106.7415m);
        s.App.Sql.Results.Enqueue(handoverTable);

        var detail = await s.App.Sender.Send(new GetActiveDriverTripQuery());
        Assert.NotNull(detail);
        Assert.Equal(new GeoPoint(10.8012m, 106.7415m), detail!.HandoverPoint);
        Assert.Equal(200_000m, detail.CashToCollect);
        Assert.Equal(("Chị Hoa", "0987654321"), (detail.SenderName, detail.SenderPhone));
        Assert.Equal(("Cửa hầm B1", "Gọi trước 15 phút"), (detail.PickupNote, detail.DropoffNote));
        Assert.NotNull(detail.Proof);
        var inc = Assert.Single(detail.Incidents);
        Assert.False(inc.ReportedByYou);
        Assert.DoesNotContain("chạy ẩu", inc.Description);
        Assert.Empty(inc.PhotoUrls);

        // 3. GetDriverTripDetailQuery for unknown/unowned order -> NotFoundException
        s.App.Sql.Results.Enqueue(DriverContextTable(s.Profile.Id));
        s.App.Sql.Results.Enqueue(orderTable.Clone());
        await Assert.ThrowsAsync<NotFoundException>(() => s.App.Sender.Send(new GetDriverTripDetailQuery(999)));
    }

    [Fact]
    public async Task GetDriverTripDetail_signs_private_photos_DEF011()
    {
        var s = new Setup();
        const string json = FakeFileStorage.MixedPhotosJson;
        s.App.Sql.CustomQuery = (sql, _) =>
            sql.Contains("FROM cargo_details") ? FakeSql.Row(("PhotoUrls", json))
            : sql.Contains("FROM proof_of_deliveries") ? FakeSql.Row(("PickupPhotoUrls", json), ("DeliveryPhotoUrl", FakeFileStorage.PrivatePhoto))
            : sql.Contains("FROM order_status_histories") ? new DataTable()
            : sql.Contains("FROM in_transit_incidents") ? FakeSql.Row(("ReportedBy", s.Driver.Id), ("PhotoUrls", json))
            : sql.Contains("FROM users") ? DriverContextTable(s.Profile.Id)
            : FakeSql.Row(("Id", 1L), ("OrderStatus", "InTransit"));

        var detail = await s.App.Sender.Send(new GetDriverTripDetailQuery(1));

        Assert.Equal(FakeFileStorage.MixedPhotosViewed, detail.Cargo.PhotoUrls);
        Assert.Equal(FakeFileStorage.MixedPhotosViewed, detail.Proof!.PickupPhotoUrls);
        Assert.Equal(FakeFileStorage.SignedPhoto, detail.Proof.DeliveryPhotoUrl);
        Assert.Equal(FakeFileStorage.MixedPhotosViewed, Assert.Single(detail.Incidents).PhotoUrls);
    }

    private static List<string> ReassignedAcceptedOrder(Setup s, DataTable handover, DataTable vehicleLog)
    {
        var executed = new List<string>();
        s.App.Sql.CustomQuery = (sql, _) =>
        {
            executed.Add(sql);
            return sql.Contains("resolution_decision = 'ReassignDriver'") ? handover
                : sql.Contains("FROM driver_location_logs") ? vehicleLog
                : sql.Contains("FROM proof_of_deliveries") ? FakeSql.Row(("ProofStatus", "Verified"))
                : sql.Contains("FROM cargo_details") ? FakeSql.Row(("Quantity", 1))
                : sql.Contains("FROM order_status_histories") || sql.Contains("FROM in_transit_incidents") ? new DataTable()
                : sql.Contains("FROM users") ? DriverContextTable(s.Profile.Id)
                : FakeSql.Row(("Id", 1L), ("OrderStatus", "Accepted"));
        };
        return executed;
    }

    [Theory]
    [InlineData("Customer")]
    [InlineData("Dispatcher")]
    public async Task Handover_after_a_customer_or_dispatcher_incident_is_the_old_vehicles_last_logged_gps_7_2(string reporterRole)
    {
        var s = new Setup();
        var handover = reporterRole == "Customer"
            ? FakeSql.Row(
                ("ReporterRole", reporterRole),
                ("ResolvedAt", TestApp.Start.UtcDateTime),
                ("Latitude", 10.7769m),
                ("Longitude", 106.7009m))
            : FakeSql.Row(
                ("ReporterRole", reporterRole),
                ("ResolvedAt", TestApp.Start.UtcDateTime));
        var vehicleLog = FakeSql.Row(("Latitude", 21.07m), ("Longitude", 105.87m));

        ReassignedAcceptedOrder(s, handover, vehicleLog);

        var detail = await s.App.Sender.Send(new GetDriverTripDetailQuery(1));

        Assert.Equal(new GeoPoint(21.07m, 105.87m), detail.HandoverPoint);
    }

    [Fact]
    public async Task Handover_is_null_when_the_old_vehicle_logged_no_gps_7_2()
    {
        var s = new Setup();
        var handover = FakeSql.Row(
            ("ReporterRole", "Customer"),
            ("ResolvedAt", TestApp.Start.UtcDateTime),
            ("Latitude", 10.7769m),
            ("Longitude", 106.7009m));
        var emptyVehicleLog = new DataTable();
        emptyVehicleLog.Columns.Add("Latitude", typeof(decimal));

        ReassignedAcceptedOrder(s, handover, emptyVehicleLog);

        var detail = await s.App.Sender.Send(new GetDriverTripDetailQuery(1));

        Assert.Null(detail.HandoverPoint);
    }

    [Fact]
    public async Task Handover_after_a_driver_incident_is_the_incident_point_and_reads_no_gps_log_7_2()
    {
        var s = new Setup();
        var handover = FakeSql.Row(
            ("ReporterRole", "Driver"),
            ("Latitude", 10.8012m),
            ("Longitude", 106.7415m));

        var executed = ReassignedAcceptedOrder(s, handover, new DataTable());

        var detail = await s.App.Sender.Send(new GetDriverTripDetailQuery(1));

        Assert.Equal(new GeoPoint(10.8012m, 106.7415m), detail.HandoverPoint);
        Assert.DoesNotContain(executed, sql => sql.Contains("FROM driver_location_logs"));
    }

    private static DataTable FormerTripListTable(DateTime reassignedAt)
    {
        var table = FakeSql.Row(
            ("Id", 77L),
            ("OrderCode", "MM20261108077"),
            ("OrderStatus", "Completed"),
            ("TotalFee", 300_000m),
            ("CommissionAmount", 30_000m),
            ("PaymentMethod", "Cash"),
            ("PaymentStatus", "Paid"),
            ("CustomerName", "Lê Thị Khách"),
            ("CustomerPhone", "0909000001"),
            ("ReceiverName", "Người Nhận"),
            ("ReceiverPhone", "0988777666"),
            ("CreatedAt", TestApp.Start.UtcDateTime),
            ("DeliveredAt", reassignedAt.AddHours(1)),
            ("CompletedAt", reassignedAt.AddHours(2)),
            ("ReassignedAt", reassignedAt),
            ("StatusBeforeReassign", "InTransit"));
        return table;
    }

    [Fact]
    public async Task A_trip_reassigned_to_another_driver_stays_in_the_old_drivers_history_without_earnings_7_2()
    {
        var s = new Setup();
        var reassignedAt = TestApp.Start.UtcDateTime.AddMinutes(30);
        s.App.Sql.Results.Enqueue(DriverContextTable(s.Profile.Id));
        s.App.Sql.ScalarResult = 1;
        s.App.Sql.Results.Enqueue(FormerTripListTable(reassignedAt));

        var list = await s.App.Sender.Send(new GetDriverTripsQuery());

        var trip = Assert.Single(list.Items);
        Assert.True(trip.ReassignedAway);
        Assert.Equal(reassignedAt, trip.ReassignedAt!.Value.UtcDateTime);
        Assert.Equal("InTransit", trip.OrderStatus); // last status the old driver saw, not the new driver's progress
        Assert.Equal((0m, 0m), (trip.CommissionAmount, trip.DriverEarning)); // GB-37: the new driver earns the trip
        Assert.Equal(("", ""), (trip.CustomerPhone, trip.ReceiverPhone));
        Assert.Null(trip.DeliveredAt);
        Assert.Null(trip.CompletedAt);
        Assert.Equal(true, s.App.Sql.LastParameters["IncludeFormer"]);
        Assert.Equal(s.Driver.Id, s.App.Sql.LastParameters["DriverUserId"]);
        Assert.Contains("changed_by_user_id = @DriverUserId", s.App.Sql.LastSql);
    }

    [Theory]
    [InlineData(OrderView.Active, null, false)]
    [InlineData(OrderView.Completed, null, false)]
    [InlineData(OrderView.Cancelled, null, false)]
    [InlineData(OrderView.History, null, true)]
    [InlineData(OrderView.All, OrderStatus.Completed, false)]
    public async Task Reassigned_trips_show_only_in_the_all_and_history_views_7_2(OrderView view, OrderStatus? status, bool included)
    {
        var s = new Setup();
        s.App.Sql.Results.Enqueue(DriverContextTable(s.Profile.Id));
        s.App.Sql.ScalarResult = 0;

        await s.App.Sender.Send(new GetDriverTripsQuery(View: view, Status: status));

        Assert.Equal(included, s.App.Sql.LastParameters["IncludeFormer"]);
    }

    [Fact]
    public async Task The_old_driver_sees_a_reassigned_trip_up_to_the_reassignment_only_7_2()
    {
        var s = new Setup();
        var start = TestApp.Start.UtcDateTime;
        var reassignedAt = start.AddMinutes(30);
        s.App.Sql.CustomQuery = (sql, _) =>
        {
            if (sql.Contains("FROM users"))
                return DriverContextTable(s.Profile.Id);
            if (sql.Contains("FROM cargo_details"))
                return FakeSql.Row(("Quantity", 1), ("PhotoUrls", "[]"));
            if (sql.Contains("FROM proof_of_deliveries"))
                return FakeSql.Row(("PickupPhotoUrls", "[\"https://res.cloudinary.com/demo/new-driver.jpg\"]"), ("ProofStatus", "Verified"));
            if (sql.Contains("FROM shipping_orders") && !sql.Contains("AS ReassignedAt"))
                return new DataTable(); // no longer the driver's own order
            if (sql.Contains("FROM order_status_histories") && !sql.Contains("FROM shipping_orders"))
            {
                var history = new DataTable();
                history.Columns.Add("ToStatus", typeof(string));
                history.Columns.Add("ChangedByRole", typeof(string));
                history.Columns.Add("ChangedAt", typeof(DateTime));
                history.Rows.Add("Accepted", "Driver", start);
                history.Rows.Add("Accepted", "Dispatcher", reassignedAt);
                history.Rows.Add("Arrived", "Driver", reassignedAt.AddMinutes(10));
                history.Rows.Add("Completed", "System", reassignedAt.AddHours(2));
                return history;
            }
            if (sql.Contains("FROM in_transit_incidents"))
            {
                var incidents = new DataTable();
                incidents.Columns.Add("Id", typeof(long));
                incidents.Columns.Add("Description", typeof(string));
                incidents.Columns.Add("ReportedBy", typeof(long));
                incidents.Columns.Add("CreatedAt", typeof(DateTime));
                incidents.Rows.Add(2L, "Khách phàn nàn tài xế mới", s.Customer.Id, reassignedAt.AddMinutes(20));
                incidents.Rows.Add(1L, "Xe hỏng", s.Driver.Id, start.AddMinutes(20));
                return incidents;
            }
            return FakeSql.Row(
                ("Id", 1L),
                ("OrderStatus", "Completed"),
                ("TotalFee", 300_000m),
                ("CommissionAmount", 30_000m),
                ("PaymentMethod", "Cash"),
                ("PaymentStatus", "Unpaid"),
                ("CustomerName", "Lê Thị Khách"),
                ("CustomerPhone", "0909000001"),
                ("ReceiverPhone", "0988777666"),
                ("SenderPhone", "0987654321"),
                ("DeliveredAt", reassignedAt.AddHours(1)),
                ("CompletedAt", reassignedAt.AddHours(2)),
                ("RatingStars", 5),
                ("RatedAt", reassignedAt.AddHours(3)),
                ("ReassignedAt", reassignedAt),
                ("StatusBeforeReassign", "InTransit"));
        };

        var detail = await s.App.Sender.Send(new GetDriverTripDetailQuery(1));

        Assert.True(detail.ReassignedAway);
        Assert.Equal(reassignedAt, detail.ReassignedAt!.Value.UtcDateTime);
        Assert.Equal("InTransit", detail.OrderStatus);
        Assert.Equal(["Accepted", "Accepted"], detail.StatusHistories.Select(h => h.ToStatus));
        Assert.Equal(1L, Assert.Single(detail.Incidents).Id);
        Assert.Equal(("", "", null), (detail.CustomerPhone, detail.ReceiverPhone, detail.SenderPhone));
        Assert.Equal((0m, 0m, 0m), (detail.CommissionAmount, detail.DriverEarning, detail.CashToCollect));
        Assert.Null(detail.Proof);
        Assert.Null(detail.HandoverPoint);
        Assert.Null(detail.Rating);
        Assert.Null(detail.DeliveredAt);
        Assert.Null(detail.CompletedAt);
    }

    [Fact]
    public async Task The_current_drivers_trip_is_not_marked_reassigned_7_2()
    {
        var s = new Setup();
        s.App.Sql.CustomQuery = (sql, _) =>
            sql.Contains("FROM users") ? DriverContextTable(s.Profile.Id)
            : sql.Contains("FROM cargo_details") ? FakeSql.Row(("Quantity", 1))
            : sql.Contains("FROM proof_of_deliveries") || sql.Contains("FROM in_transit_incidents")
              || sql.Contains("FROM order_status_histories") && !sql.Contains("FROM shipping_orders") ? new DataTable()
            : FakeSql.Row(("Id", 1L), ("OrderStatus", "InTransit"), ("CustomerPhone", "0909000001"));

        var detail = await s.App.Sender.Send(new GetDriverTripDetailQuery(1));

        Assert.False(detail.ReassignedAway);
        Assert.Null(detail.ReassignedAt);
        Assert.Equal("0909000001", detail.CustomerPhone);
    }

    [Fact]
    public async Task A_trip_the_driver_never_worked_on_is_still_not_found()
    {
        var s = new Setup();
        var queries = new List<string>();
        s.App.Sql.CustomQuery = (sql, _) =>
        {
            queries.Add(sql);
            return sql.Contains("FROM users") ? DriverContextTable(s.Profile.Id) : new DataTable();
        };

        await Assert.ThrowsAsync<NotFoundException>(() => s.App.Sender.Send(new GetDriverTripDetailQuery(999)));

        var formerLookup = Assert.Single(queries, q => q.Contains("AS ReassignedAt"));
        Assert.Contains("changed_by_user_id = @DriverUserId", formerLookup);
        Assert.Equal(s.Driver.Id, s.App.Sql.LastParameters["DriverUserId"]);
    }

    [Fact]
    public async Task Trip_detail_incidents_include_reporter_role_DEFST01()
    {
        var s = new Setup();
        var incidentRows = new DataTable();
        incidentRows.Columns.Add("Id", typeof(long));
        incidentRows.Columns.Add("IncidentType", typeof(string));
        incidentRows.Columns.Add("Description", typeof(string));
        incidentRows.Columns.Add("PhotoUrls", typeof(string));
        incidentRows.Columns.Add("ReportedBy", typeof(long));
        incidentRows.Columns.Add("ReporterRole", typeof(string));
        incidentRows.Columns.Add("ResolutionStatus", typeof(string));
        incidentRows.Columns.Add("ResolutionDecision", typeof(string));
        incidentRows.Columns.Add("ResolutionNote", typeof(string));
        incidentRows.Columns.Add("CreatedAt", typeof(DateTime));
        incidentRows.Columns.Add("ResolvedAt", typeof(DateTime));
        incidentRows.Rows.Add(10L, "VehicleBreakdown", "Hỏng xe trước đó", "[]", 999L, "Driver",
            "Resolved", "ReassignDriver", "Đổi tài xế", TestApp.Start.UtcDateTime, TestApp.Start.AddMinutes(5).UtcDateTime);

        s.App.Sql.CustomQuery = (sql, _) =>
            sql.Contains("FROM users") ? DriverContextTable(s.Profile.Id)
            : sql.Contains("FROM cargo_details") ? FakeSql.Row(("Quantity", 1))
            : sql.Contains("FROM in_transit_incidents") ? incidentRows
            : sql.Contains("FROM proof_of_deliveries")
              || sql.Contains("FROM order_status_histories") && !sql.Contains("FROM shipping_orders") ? new DataTable()
            : FakeSql.Row(("Id", 1L), ("OrderStatus", "InTransit"), ("CustomerPhone", "0909000001"));

        var detail = await s.App.Sender.Send(new GetDriverTripDetailQuery(1));

        var incident = Assert.Single(detail.Incidents);
        Assert.False(incident.ReportedByYou);
        Assert.Equal("Driver", incident.ReportedByRole);
    }

    private static DataTable DriverContextTable(long driverProfileId)
    {
        var dt = new DataTable();
        dt.Columns.Add("AccountStatus", typeof(string));
        dt.Columns.Add("DriverProfileId", typeof(long));
        dt.Columns.Add("ApprovalStatus", typeof(string));
        dt.Columns.Add("BankName", typeof(string));
        dt.Columns.Add("BankAccountNumber", typeof(string));
        dt.Columns.Add("BankAccountHolder", typeof(string));
        dt.Rows.Add("Active", driverProfileId, "Approved", "Vietcombank", "0071001234567", "NGUYEN VAN TAI");
        return dt;
    }
}

