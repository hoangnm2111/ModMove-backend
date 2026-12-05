using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.Trips.Commands.ConfirmPickup;

public sealed record ConfirmPickupRequest(IReadOnlyList<string> PhotoUrls);

/// <summary>
/// UC-DRV-13, GB-11, DECISIONS 6.3, 6.5: the assigned driver sends 0..5 pickup photos (Arrived -> PickedUp, or straight on to
/// InTransit with none),
/// or resubmits at least one new pickup photo after customer rejection (at most 5 submissions in all).
/// </summary>
public sealed record ConfirmPickupCommand(long OrderId, IReadOnlyList<string> PhotoUrls) : ICommand;

