using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.Refunds.Commands.ReplyToDriverInfoRequest;

/// <summary>
/// UC-DIS-14, GB-43: the targeted driver answers the Dispatcher's request for more information with text and
/// optional photos (at most 5 driver photos in all, separate from the customer's quota).
/// </summary>
public sealed record ReplyToDriverInfoRequestCommand(long RefundId, string Reply, IReadOnlyList<string>? PhotoUrls) : ICommand;
