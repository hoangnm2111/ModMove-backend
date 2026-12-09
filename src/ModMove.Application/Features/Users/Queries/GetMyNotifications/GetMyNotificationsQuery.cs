using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.Users.Queries.GetMyNotifications;

/// <summary>
/// The bell of the Customer and Driver apps (DECISIONS B17): the user's latest stored notifications, newest first, and how
/// many of all their notifications are still unread.
/// </summary>
public sealed record GetMyNotificationsQuery : IQuery<MyNotificationsResponse>;

public sealed record MyNotificationsResponse(IReadOnlyList<NotificationItemResponse> Items, int UnreadCount);

/// <param name="Data">Same keys the realtime event carried (orderId, ...); null when there were none.</param>
public sealed record NotificationItemResponse(
    long Id, string Type, string Title, string Body, IReadOnlyDictionary<string, string>? Data, DateTimeOffset CreatedAt, bool IsRead);
