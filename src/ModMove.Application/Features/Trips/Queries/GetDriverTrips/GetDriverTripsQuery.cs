using ModMove.Application.Common.Messaging;
using ModMove.Application.Common.Models;
using ModMove.Application.Features.Orders.Queries.GetMyOrders;
using ModMove.Domain.Enums;

namespace ModMove.Application.Features.Trips.Queries.GetDriverTrips;

/// <summary>
/// UC-DRV-11: the signed-in driver's assigned trips (active and history), newest first. The All and History views
/// also list trips the Dispatcher gave to another driver (<see cref="DriverTripSummaryResponse.ReassignedAway"/>, 7.2).
/// </summary>
public sealed record GetDriverTripsQuery(
    int Page = 1,
    int PageSize = 20,
    OrderView View = OrderView.All,
    string? Search = null,
    OrderStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null) : IQuery<PagedResult<DriverTripSummaryResponse>>;

public sealed record DriverTripSummaryResponse(
    long Id,
    string OrderCode,
    string OrderStatus,
    string PickupAddress,
    string DropoffAddress,
    string VehicleTypeName,
    decimal EstimatedDistanceKm,
    int EstimatedDurationMin,
    bool HasLoadingService,
    decimal TotalFee,
    decimal CommissionAmount,
    decimal DriverEarning,
    string PaymentMethod,
    string? PayerRole,
    string PaymentStatus,
    string CustomerName,
    string CustomerPhone,
    string ReceiverName,
    string ReceiverPhone,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DeliveredAt,
    DateTimeOffset? CompletedAt,
    // DECISIONS 7.2, GB-37: the trip now belongs to another driver. OrderStatus is the status at the reassignment;
    // earnings are 0 and the contact phones are blank.
    bool ReassignedAway = false,
    DateTimeOffset? ReassignedAt = null);

