using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.MasterData.Coupons.Commands.SetCouponStatus;

/// <summary>Enables or disables a coupon (SRS III.4.7).</summary>
public sealed record SetCouponStatusCommand(long Id, bool IsActive) : ICommand;
