using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.Users.Commands.MarkNotificationsRead;

/// <summary>The user opened the notification list: every unread notification of theirs becomes read, so the bell goes back to 0.</summary>
public sealed record MarkNotificationsReadCommand : ICommand;
