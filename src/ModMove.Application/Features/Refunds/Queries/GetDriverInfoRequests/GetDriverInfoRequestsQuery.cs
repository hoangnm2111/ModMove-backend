using ModMove.Application.Common.Messaging;
using ModMove.Application.Common.Models;

namespace ModMove.Application.Features.Refunds.Queries.GetDriverInfoRequests;

/// <summary>
/// UC-DIS-14, GB-43: list Dispatcher information requests targeted at the signed-in driver, pending replies first.
/// Never exposes customer payout accounts or raw complaint details.
/// </summary>
public sealed record GetDriverInfoRequestsQuery(int Page = 1, int PageSize = 20) : IQuery<PagedResult<DriverInfoRequestItemResponse>>;

public sealed record DriverInfoRequestItemResponse(
    long RefundId,
    long OrderId,
    string OrderCode,
    string SourceType,
    string RefundStatus,
    string Question,
    bool WaitingForYourReply,
    string? DriverReply,
    DateTimeOffset CreatedAt);
