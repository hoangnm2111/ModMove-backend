using Microsoft.AspNetCore.Mvc;
using ModMove.Application.Features.Matching.Commands.AcceptOrder;
using ModMove.Application.Features.Matching.Queries.GetNearbyOrderDetail;
using ModMove.Application.Features.Matching.Queries.GetNearbyOrders;

namespace ModMove.WebApi.Controllers.Driver;

/// <summary>Driver only (RoleConvention): api/driver/matching. Dispatch Job Alert &amp; Job Details screens (UC-DRV-08..10).</summary>
public sealed class MatchingController : ApiControllerBase
{
    /// <summary>
    /// UC-DRV-08: Pending orders within <c>MATCHING_RADIUS_KM</c> (5 km) of the driver's last GPS point that match the
    /// driver's vehicle type and (for cash orders) deposit balance, sorted nearest pickup first.
    /// </summary>
    [HttpGet("orders")]
    [ProducesResponseType(typeof(IReadOnlyList<NearbyOrderDto>), StatusCodes.Status200OK)]
    public Task<IReadOnlyList<NearbyOrderDto>> GetNearbyOrders(CancellationToken cancellationToken) =>
        Sender.Send(new GetNearbyOrdersQuery(), cancellationToken);

    /// <summary>
    /// UC-DRV-09: full detail of a candidate <c>Pending</c> order (fare breakdown, cargo, countdown and eligibility).
    /// Returns 409 CONFLICT if already taken by another driver, or 422 ORDER_CANCELLED / ORDER_NOT_AVAILABLE if closed.
    /// </summary>
    [HttpGet("orders/{id:long}")]
    [ProducesResponseType(typeof(NearbyOrderDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<NearbyOrderDetailResponse> GetOrderDetail(long id, CancellationToken cancellationToken) =>
        Sender.Send(new GetNearbyOrderDetailQuery(id), cancellationToken);

    /// <summary>
    /// UC-DRV-10, GB-08: the first eligible driver to accept takes the order; a second driver gets 409 CONFLICT.
    /// </summary>
    [HttpPost("orders/{id:long}/accept")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> AcceptOrder(long id, CancellationToken cancellationToken)
    {
        await Sender.Send(new AcceptOrderCommand(id), cancellationToken);
        return NoContent();
    }
}

