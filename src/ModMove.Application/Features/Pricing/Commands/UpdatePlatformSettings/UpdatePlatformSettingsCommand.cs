using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.Pricing.Commands.UpdatePlatformSettings;

/// <summary>
/// UC-ADM-13 and DECISIONS C8: change any of the Administrator-editable settings. A null field is left as it is,
/// so one call can change one value or several. <see cref="CommissionRate"/> is a fraction (0.10 = 10%).
/// <see cref="RequiredDeposit"/> is the deposit every driver needs to receive orders (REQUIRED_DEPOSIT, GB-16, GB-32).
/// <see cref="ArrivalRadiusMeters"/> is how close (meters) the driver app requires the driver to be to confirm arrival,
/// collect cash and complete delivery (ARRIVAL_RADIUS_M, GB-52); 0 turns the check off.
/// </summary>
public sealed record UpdatePlatformSettingsCommand(
    decimal? CommissionRate,
    decimal? LoadingFee,
    decimal? RequiredDeposit,
    decimal? MatchingRadiusKm,
    decimal? ArrivalRadiusMeters = null) : ICommand;
