using System.Data;
using Dapper;
using ModMove.Application.Common.Interfaces;

namespace ModMove.Application.Features.Tracking;

internal sealed record Handover(GeoPoint? Vehicle);

/// <summary>
/// DECISIONS 7.2: locates the old vehicle after a mid-trip reassignment (post-pickup).
/// Driver-reported incidents use the incident coordinates; Customer- or Dispatcher-reported incidents fall back
/// to the previous driver's last GPS log on the order at or before the reassignment.
/// </summary>
internal static class HandoverPoint
{
    // The proof row exists once the cargo was picked up, so an earlier reassignment before pickup does not count.
    private const string HandoverSql = """
        SELECT i.latitude AS Latitude, i.longitude AS Longitude,
               rep.role AS ReporterRole, i.resolved_at AS ResolvedAt
        FROM in_transit_incidents i
        JOIN users rep ON rep.id = i.reported_by
        JOIN proof_of_deliveries p ON p.order_id = i.order_id
        WHERE i.order_id = @OrderId AND i.resolution_decision = 'ReassignDriver'
        ORDER BY i.resolved_at DESC, i.id DESC
        LIMIT 1
        """;

    // A customer's incident holds the customer's phone position and a Dispatcher's none (Q6b), so the vehicle is where the
    // previous driver last logged GPS.
    private const string VehicleSql = """
        SELECT latitude AS Latitude, longitude AS Longitude
        FROM driver_location_logs
        WHERE order_id = @OrderId AND recorded_at <= @ResolvedAt
        ORDER BY recorded_at DESC
        LIMIT 1
        """;

    /// <summary>
    /// Returns <see langword="null"/> when the order has never been reassigned after pickup;
    /// returns <c>Handover(null)</c> when reassigned but the old vehicle's location is unknown.
    /// </summary>
    public static async Task<Handover?> FindAsync(
        IDbConnection connection, long orderId, CancellationToken cancellationToken)
    {
        var handover = await connection.QueryFirstOrDefaultAsync<HandoverRow>(
            new CommandDefinition(HandoverSql, new { OrderId = orderId }, cancellationToken: cancellationToken));
        if (handover is null)
            return null;

        if (handover.ReporterRole is "Customer" or "Dispatcher")
        {
            handover = await connection.QueryFirstOrDefaultAsync<HandoverRow>(
                new CommandDefinition(VehicleSql, new { OrderId = orderId, handover.ResolvedAt }, cancellationToken: cancellationToken))
                ?? new HandoverRow();
        }

        var point = handover is { Latitude: { } latitude, Longitude: { } longitude }
            ? new GeoPoint(latitude, longitude)
            : null;
        return new Handover(point);
    }

    private sealed class HandoverRow
    {
        public decimal? Latitude { get; init; }
        public decimal? Longitude { get; init; }
        public string? ReporterRole { get; init; }
        public DateTime? ResolvedAt { get; init; }
    }
}
