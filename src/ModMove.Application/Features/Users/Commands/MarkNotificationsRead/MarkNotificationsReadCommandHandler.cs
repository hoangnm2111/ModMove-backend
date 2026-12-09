using ModMove.Application.Common;
using ModMove.Application.Common.Interfaces;
using ModMove.Application.Common.Interfaces.Persistence;
using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.Users.Commands.MarkNotificationsRead;

internal sealed class MarkNotificationsReadCommandHandler(
    ICurrentUserService currentUser, IUserNotificationRepository notifications, TimeProvider clock)
    : ICommandHandler<MarkNotificationsReadCommand>
{
    public async Task Handle(MarkNotificationsReadCommand request, CancellationToken cancellationToken) =>
        await notifications.MarkAllReadAsync(currentUser.RequireUserId(), clock.GetUtcNow(), cancellationToken);
}
