using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.Refunds.Queries.GetDriverInfoRequestDetail;

/// <summary>
/// UC-DIS-14, GB-43, R-01: detail of a single Dispatcher information request for the targeted driver.
/// Never exposes payout bank details, requested/proposed amounts, or customer complaint text/photos.
/// </summary>
public sealed record GetDriverInfoRequestDetailQuery(long RefundId) : IQuery<DriverInfoRequestDetailResponse>;

public sealed record DriverInfoRequestDetailResponse(
    long RefundId,
    long OrderId,
    string OrderCode,
    string OrderStatus,
    string SourceType,
    string RefundStatus,
    string Question,
    bool WaitingForYourReply,
    string? DriverReply,
    IReadOnlyList<string> DriverEvidenceUrls,
    IReadOnlyList<string> PickupPhotoUrls,
    string? DeliveryPhotoUrl,
    DateTimeOffset CreatedAt);
