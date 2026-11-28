using Microsoft.AspNetCore.Mvc;
using ModMove.Application.Common.Models;
using ModMove.Application.Features.Incidents.Commands.ReportIncidentByDispatcher;
using ModMove.Application.Features.Monitoring.Queries.GetDispatcherOrderById;
using ModMove.Application.Features.Monitoring.Queries.GetDispatcherOrdersSummary;
using ModMove.Application.Features.Monitoring.Queries.ListDispatcherOrders;

namespace ModMove.WebApi.Controllers.Dispatcher;

public sealed class OrdersController : ApiControllerBase
{
    /// <summary>
    /// UC-DIS-01: paged list of all delivery orders for monitoring (<c>status</c>, <c>search</c> by order code / customer phone /
    /// driver name / license plate, <c>from</c>, <c>to</c>, <c>page</c>, <c>pageSize</c>) with attention flags.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<DispatcherOrderListItemResponse>), StatusCodes.Status200OK)]
    public Task<PagedResult<DispatcherOrderListItemResponse>> List(
        [FromQuery] ListDispatcherOrdersQuery query, CancellationToken cancellationToken) =>
        Sender.Send(query, cancellationToken);

    /// <summary>UC-DIS-01 Step 2: order counts across all 8 statuses for the monitoring console tabs.</summary>
    [HttpGet("summary")]
    [ProducesResponseType(typeof(DispatcherOrdersSummaryResponse), StatusCodes.Status200OK)]
    public Task<DispatcherOrdersSummaryResponse> Summary(CancellationToken cancellationToken) =>
        Sender.Send(new GetDispatcherOrdersSummaryQuery(), cancellationToken);

    /// <summary>
    /// UC-DIS-01 Step 6: full order details (timeline, customer, receiver, driver + vehicle, route, cargo + photos,
    /// proof of delivery, payments, incidents, refunds).
    /// </summary>
    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(DispatcherOrderDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<DispatcherOrderDetailResponse> GetById(long id, CancellationToken cancellationToken) =>
        Sender.Send(new GetDispatcherOrderByIdQuery(id), cancellationToken);

    /// <summary>
    /// Q6b: open an incident on a running order (Accepted…InTransit) to reassign or cancel it when nobody reported one.
    /// It is yours at once (InProgress), does not hold the trip, and the description is not shown to the customer or the driver.
    /// </summary>
    [HttpPost("{id:long}/incidents")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ReportIncident(long id, ReportIncidentByDispatcherBody body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ReportIncidentByDispatcherCommand(id, body.IncidentType, body.Description), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }
}

