using Microsoft.AspNetCore.Mvc;
using ModMove.Application.Common.Models;
using ModMove.Application.Features.Refunds.Commands.ReplyToDriverInfoRequest;
using ModMove.Application.Features.Refunds.Queries.GetDriverInfoRequestDetail;
using ModMove.Application.Features.Refunds.Queries.GetDriverInfoRequests;

namespace ModMove.WebApi.Controllers.Driver;

/// <summary>Driver side of Dispatcher information requests on complaints and incident refunds (UC-DIS-14, GB-43).</summary>
public sealed class RefundsController : ApiControllerBase
{
    /// <summary>Information requests sent to you by a Dispatcher, pending replies first.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<DriverInfoRequestItemResponse>), StatusCodes.Status200OK)]
    public Task<PagedResult<DriverInfoRequestItemResponse>> GetMine(
        [FromQuery] GetDriverInfoRequestsQuery query, CancellationToken cancellationToken) =>
        Sender.Send(query, cancellationToken);

    /// <summary>Detail of one Dispatcher information request targeted at you; someone else's -> 404.</summary>
    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(DriverInfoRequestDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<DriverInfoRequestDetailResponse> GetById(long id, CancellationToken cancellationToken) =>
        Sender.Send(new GetDriverInfoRequestDetailQuery(id), cancellationToken);

    /// <summary>Submit your explanation and optional counter-evidence photos (up to 5 driver photos in all, GB-43).</summary>
    [HttpPost("{id:long}/reply")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Reply(
        long id, ReplyToDriverInfoRequestBody body, CancellationToken cancellationToken)
    {
        await Sender.Send(new ReplyToDriverInfoRequestCommand(id, body.Reply, body.PhotoUrls), cancellationToken);
        return NoContent();
    }
}

public sealed record ReplyToDriverInfoRequestBody(string Reply, IReadOnlyList<string>? PhotoUrls);
