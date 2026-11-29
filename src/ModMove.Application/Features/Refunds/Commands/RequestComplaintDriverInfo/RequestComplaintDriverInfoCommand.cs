using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.Refunds.Commands.RequestComplaintDriverInfo;

/// <summary>
/// UC-DIS-14 (GB-43): the Dispatcher asks the assigned driver for explanation or counter-evidence regarding a complaint.
/// </summary>
public sealed record RequestComplaintDriverInfoCommand(long ComplaintId, string Note) : ICommand;
