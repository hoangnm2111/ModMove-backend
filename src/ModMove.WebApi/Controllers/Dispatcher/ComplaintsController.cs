using Microsoft.AspNetCore.Mvc;
using ModMove.Application.Common.Models;
using ModMove.Application.Features.Refunds.Commands.ProposeComplaintResolution;
using ModMove.Application.Features.Refunds.Commands.RequestComplaintDriverInfo;
using ModMove.Application.Features.Refunds.Commands.RequestComplaintInfo;
using ModMove.Application.Features.Refunds.Queries.GetComplaintById;
using ModMove.Application.Features.Refunds.Queries.ListComplaints;

namespace ModMove.WebApi.Controllers.Dispatcher;

public sealed class ComplaintsController : ApiControllerBase
{
    /// <summary>
    /// UC-DIS-11: list complaints filed by customers within 24 hours of delivery.
    /// Optional filters <c>stage</c> (NeedsReview, WaitingForCustomer, CustomerReplied, ProposedToAdmin, Closed),
    /// <c>search</c> (order code); paging <c>?page=1&amp;pageSize=20</c>.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<ComplaintListItemResponse>), StatusCodes.Status200OK)]
    public Task<PagedResult<ComplaintListItemResponse>> List([FromQuery] ListComplaintsQuery query, CancellationToken cancellationToken) =>
        Sender.Send(query, cancellationToken);

    /// <summary>
    /// UC-DIS-12 &amp; UC-DIS-13: view comprehensive complaint details and cross-check evidence against pickup photos,
    /// proof-of-delivery photo, customer ratings, trip status history, and reported in-transit incidents.
    /// </summary>
    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(ComplaintDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ComplaintDetailResponse> GetById(long id, CancellationToken cancellationToken) =>
        Sender.Send(new GetComplaintByIdQuery(id), cancellationToken);

    /// <summary>
    /// UC-DIS-14 (DECISIONS 7.4): request additional information or evidence from the customer regarding the complaint.
    /// </summary>
    [HttpPost("{id:long}/request-info")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> RequestInfo(long id, RequestComplaintInfoBody body, CancellationToken cancellationToken)
    {
        await Sender.Send(new RequestComplaintInfoCommand(id, body.Note), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// UC-DIS-14 (GB-43): request additional explanation or counter-evidence from the driver regarding the complaint.
    /// </summary>
    [HttpPost("{id:long}/request-driver-info")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> RequestDriverInfo(long id, RequestComplaintInfoBody body, CancellationToken cancellationToken)
    {
        await Sender.Send(new RequestComplaintDriverInfoCommand(id, body.Note), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// UC-DIS-15 / UC-DIS-09 / UC-DIS-17: propose full, partial or no refund (amount 0) with a justification,
    /// submitting the proposal to the Administrator for approval.
    /// </summary>
    [HttpPost("{id:long}/proposal")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Propose(long id, ProposeComplaintResolutionBody body, CancellationToken cancellationToken)
    {
        await Sender.Send(new ProposeComplaintResolutionCommand(id, body.Amount, body.Reason), cancellationToken);
        return NoContent();
    }
}

public sealed record RequestComplaintInfoBody(string Note);
public sealed record ProposeComplaintResolutionBody(decimal Amount, string Reason);
