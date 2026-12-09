using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ModMove.Domain.Entities;

namespace ModMove.Infrastructure.Persistence.Configurations;

internal sealed class UserNotificationConfiguration : IEntityTypeConfiguration<UserNotification>
{
    public void Configure(EntityTypeBuilder<UserNotification> builder)
    {
        builder.ToTable("user_notifications");
        builder.Property(n => n.Type).HasMaxLength(60);
        builder.Property(n => n.Title).HasMaxLength(UserNotification.MaxTitleLength);
        builder.Property(n => n.Body).HasMaxLength(UserNotification.MaxBodyLength);
        builder.Property(n => n.DataJson).HasMaxLength(2000);
        builder.Ignore(n => n.IsRead);

        // The list reads a user's newest rows; the bell counts the unread ones.
        builder.HasIndex(n => new { n.UserId, n.CreatedAt });
        builder.HasIndex(n => new { n.UserId, n.ReadAt });
        builder.HasOne<User>().WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
