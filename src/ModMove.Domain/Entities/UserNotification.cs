using ModMove.Domain.Common;

namespace ModMove.Domain.Entities;

/// <summary>
/// One notification kept for a user (DECISIONS B17): the bell lists these and counts the unread ones, so an event that
/// arrived while the app was closed or offline is still there at the next sign-in. Written by NotificationService
/// before the realtime and push sends; <see cref="ReadAt"/> is set when the user opens the list.
/// </summary>
public sealed class UserNotification : BaseCreatedEntity, IAggregateRoot
{
    public const int MaxTitleLength = 200;
    public const int MaxBodyLength = 1000;

    private UserNotification() { }

    public long UserId { get; private set; }

    /// <summary>Event type the apps map to an icon and a screen, e.g. ORDER_ACCEPTED.</summary>
    public string Type { get; private set; } = null!;

    public string Title { get; private set; } = null!;
    public string Body { get; private set; } = null!;

    /// <summary>The notification's data (orderId, ...) as a JSON object of strings; null when it had none.</summary>
    public string? DataJson { get; private set; }

    public DateTimeOffset? ReadAt { get; private set; }

    public bool IsRead => ReadAt is not null;

    public static UserNotification Create(long userId, string type, string title, string body, string? dataJson) => new()
    {
        UserId = userId,
        Type = type,
        Title = Clip(title, MaxTitleLength),
        Body = Clip(body, MaxBodyLength),
        DataJson = dataJson,
    };

    public void MarkRead(DateTimeOffset now) => ReadAt ??= now;

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];
}
