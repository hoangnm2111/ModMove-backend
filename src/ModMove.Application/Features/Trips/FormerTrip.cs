namespace ModMove.Application.Features.Trips;

/// <summary>
/// DECISIONS 7.2, GB-37: an order the driver worked on before the Dispatcher gave it to another driver. It stays in the
/// driver's trip history, read up to the reassignment, without earnings. Read from order_status_histories (no extra
/// table): a step the driver took (a Driver row with their user id), then a Dispatcher row back to Accepted.
/// SQL fragments for an order aliased <c>o</c>, with parameters <c>@DriverProfileId</c> and <c>@DriverUserId</c>.
/// </summary>
internal static class FormerTrip
{
    private const string LastStepSql = """
        (SELECT MAX(dh.created_at) FROM order_status_histories dh
         WHERE dh.order_id = o.id AND dh.changed_by_role = 'Driver' AND dh.changed_by_user_id = @DriverUserId)
        """;

    private const string ReassignmentFilterSql = $"""
        rh.order_id = o.id AND rh.changed_by_role = 'Dispatcher' AND rh.to_status = 'Accepted'
          AND rh.created_at >= {LastStepSql}
        """;

    /// <summary>When the order was taken from the driver: the first reassignment after the driver's last step.</summary>
    public const string ReassignedAtSql = $"""
        (SELECT MIN(rh.created_at) FROM order_status_histories rh WHERE {ReassignmentFilterSql})
        """;

    /// <summary>The order status the driver last saw, just before the reassignment.</summary>
    public const string StatusBeforeSql = $"""
        (SELECT rh.from_status FROM order_status_histories rh WHERE {ReassignmentFilterSql}
         ORDER BY rh.created_at, rh.id LIMIT 1)
        """;

    /// <summary>The order now belongs to another driver and was reassigned away from this one.</summary>
    public const string ConditionSql = $"""
        (o.driver_profile_id <> @DriverProfileId AND {ReassignedAtSql} IS NOT NULL)
        """;

    /// <summary>Select list: both columns are NULL for the driver's own orders.</summary>
    public const string ColumnsSql = $"""
        CASE WHEN o.driver_profile_id = @DriverProfileId THEN NULL ELSE {ReassignedAtSql} END AS ReassignedAt,
        CASE WHEN o.driver_profile_id = @DriverProfileId THEN NULL ELSE {StatusBeforeSql} END AS StatusBeforeReassign
        """;
}
