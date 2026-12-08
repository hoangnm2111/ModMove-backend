using Microsoft.EntityFrameworkCore;
using ModMove.Application.Common.Interfaces.Persistence;
using ModMove.Domain.Entities;

namespace ModMove.Infrastructure.Persistence.Repositories;

public sealed class UserNotificationRepository(ApplicationDbContext dbContext)
    : Repository<UserNotification>(dbContext), IUserNotificationRepository
{
    public Task<int> MarkAllReadAsync(long userId, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        Set.Where(n => n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), cancellationToken);
}
