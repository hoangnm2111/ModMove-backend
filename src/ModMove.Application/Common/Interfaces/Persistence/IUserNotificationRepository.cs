using ModMove.Domain.Entities;

namespace ModMove.Application.Common.Interfaces.Persistence;

public interface IUserNotificationRepository : IRepository<UserNotification>
{
    /// <summary>Marks every unread notification of the user as read at <paramref name="now"/>. Runs immediately, outside SaveChanges.</summary>
    Task<int> MarkAllReadAsync(long userId, DateTimeOffset now, CancellationToken cancellationToken = default);
}
