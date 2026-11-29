using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.Refunds.Commands.RequestIncidentRefundDriverInfo;

/// <summary>
/// UC-DIS-14 (GB-43): the Dispatcher asks the driver for explanation or counter-evidence on the refund requested because of an incident.
/// </summary>
public sealed record RequestIncidentRefundDriverInfoCommand(long IncidentId, string Note) : ICommand;
