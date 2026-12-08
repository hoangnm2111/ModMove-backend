using Microsoft.AspNetCore.Mvc;
using ModMove.Application.Features.Users.Commands.MarkNotificationsRead;
using ModMove.Application.Features.Users.Queries.GetMyNotifications;

namespace ModMove.WebApi.Controllers.Account;

public sealed class NotificationsController : ApiControllerBase
{
    /// <summary>The bell: the latest stored notifications (newest first) and the unread count (B17).</summary>
    [HttpGet]
    public Task<MyNotificationsResponse> Get(CancellationToken cancellationToken) =>
        Sender.Send(new GetMyNotificationsQuery(), cancellationToken);

    /// <summary>The user opened the list: mark all their notifications read.</summary>
    [HttpPost("read")]
    public async Task<IActionResult> MarkRead(CancellationToken cancellationToken)
    {
        await Sender.Send(new MarkNotificationsReadCommand(), cancellationToken);
        return NoContent();
    }
}
