using System.Globalization;
using ModMove.Application.Common.Interfaces;
using ModMove.Application.Common.Interfaces.Persistence;
using ModMove.Application.Common.Notifications;
using ModMove.Domain.Entities;

namespace ModMove.Application.Features.Incidents;

/// <summary>
/// DECISIONS 8.3, B12, B17 (TEAM-PLAN 102): after an incident decision is saved, inform the customer and the affected
/// driver(s), and publish <c>OrderStatusChanged</c> whenever the order changed state or driver.
/// </summary>
internal static class IncidentNotifications
{
    /// <summary>
    /// The driver an incident concerns (8.3): whoever reported a driver's incident, even after the order moved to another
    /// driver; for a customer's or a Dispatcher's incident (Q6b), the driver now holding the order.
    /// </summary>
    public static async Task<long?> DriverConcernedAsync(
        InTransitIncident incident, ShippingOrder order, IUserRepository users, IDriverProfileRepository driverProfiles,
        CancellationToken cancellationToken) =>
        await IncidentHandlingRules.ReportedByDriverAsync(incident, users, cancellationToken)
            ? incident.ReportedBy
            : await Orders.DriverNotifications.DriverUserIdAsync(driverProfiles, order, cancellationToken);

    /// <summary>
    /// DECISIONS Q10: an incident is back to Open; only Dispatchers are told, so one of them takes it. For the customer and
    /// the driver it is still being handled.
    /// </summary>
    public static Task NotifyReleasedAsync(INotificationService notifications, InTransitIncident incident, CancellationToken cancellationToken) =>
        notifications.NotifyDispatchersAsync(new Notification(
            "INCIDENT_RELEASED", "Sự cố cần người tiếp nhận",
            $"Sự cố #{incident.Id} vừa được trả lại, cần Điều phối viên khác tiếp nhận.",
            new Dictionary<string, string>
            {
                ["incidentId"] = incident.Id.ToString(CultureInfo.InvariantCulture),
                ["orderId"] = incident.OrderId.ToString(CultureInfo.InvariantCulture),
            }), cancellationToken);

    /// <summary>
    /// DECISIONS 8.3: a Dispatcher took over the incident; the customer and the driver it concerns (<paramref name="driverUserId"/>) are told.
    /// The driver's text is the same for every incident, so a customer's report is never repeated to the driver.
    /// </summary>
    public static async Task NotifyHandlingStartedAsync(
        INotificationService notifications, ShippingOrder order, long? driverUserId,
        InTransitIncident incident, CancellationToken cancellationToken)
    {
        var incidentId = incident.Id.ToString(CultureInfo.InvariantCulture);
        await notifications.NotifyCustomerAsync(
            order, CustomerEvent.IncidentInProgress, cancellationToken, null, ("incidentId", incidentId));

        if (driverUserId is not { } userId)
            return;

        var (type, title, template) = DriverNotifications.GetTemplate(DriverEvent.IncidentInProgress);
        var data = new Dictionary<string, string>
        {
            ["orderId"] = order.Id.ToString(CultureInfo.InvariantCulture),
            ["incidentId"] = incidentId,
        };
        await notifications.NotifyAsync(
            userId,
            new Notification(type, title, string.Format(CultureInfo.InvariantCulture, template, order.OrderCode), data),
            cancellationToken);
    }

    public static async Task NotifyContinueTripAsync(
        INotificationService notifications, ShippingOrder order, long? driverUserId,
        InTransitIncident incident, string reason, CancellationToken cancellationToken)
    {
        await notifications.NotifyCustomerAsync(
            order, CustomerEvent.IncidentResolved, cancellationToken, $"Chuyến đi tiếp tục. {reason}");

        await NotifyDriverDecisionAsync(
            notifications, driverUserId, order, incident, "ContinueTrip",
            "Quyết định xử lý sự cố",
            $"Điều phối viên yêu cầu tiếp tục đơn {order.OrderCode}. {reason}",
            cancellationToken);
    }

    /// <summary>
    /// DECISIONS B17: a driver hears the decision on their report even after the order moved to another driver. Returns the
    /// drivers who reported any of <paramref name="incidents"/>, once each, without those in <paramref name="alreadyTold"/>.
    /// </summary>
    public static async Task<IReadOnlyList<long>> PreviousDriverReportersAsync(
        IEnumerable<InTransitIncident> incidents, IReadOnlyCollection<long> alreadyTold, IUserRepository users,
        CancellationToken cancellationToken)
    {
        var reporters = new List<long>();
        foreach (var incident in incidents)
        {
            if (!alreadyTold.Contains(incident.ReportedBy)
                && !reporters.Contains(incident.ReportedBy)
                && await IncidentHandlingRules.ReportedByDriverAsync(incident, users, cancellationToken))
            {
                reporters.Add(incident.ReportedBy);
            }
        }

        return reporters;
    }

    public static async Task NotifyReassignedAsync(
        INotificationService notifications, ShippingOrder order, long? oldDriverUserId, long newDriverUserId,
        InTransitIncident incident, string reason, IReadOnlyList<long> previousReporters, CancellationToken cancellationToken)
    {
        // Drivers do not join order-{id} groups (B12), so both the old and the new driver need OrderStatusChanged.
        await notifications.PublishOrderStatusAsync(order, newDriverUserId, cancellationToken);
        if (oldDriverUserId is { } oldUid && oldUid != newDriverUserId)
            await notifications.PublishOrderStatusAsync(order, oldUid, cancellationToken);

        await notifications.NotifyCustomerAsync(
            order, CustomerEvent.IncidentResolved, cancellationToken, $"Đơn đã được chuyển sang tài xế mới. {reason}");

        var movedAway = oldDriverUserId is { } old ? previousReporters.Prepend(old) : previousReporters;
        foreach (var userId in movedAway)
        {
            await NotifyDriverDecisionAsync(
                notifications, userId, order, incident, "ReassignDriver",
                "Đơn đã chuyển tài xế",
                $"Đơn {order.OrderCode} đã được điều phối sang tài xế khác. {reason}",
                cancellationToken);
        }

        await NotifyDriverDecisionAsync(
            notifications, newDriverUserId, order, incident, "ReassignDriver",
            "Bạn được điều phối đơn mới",
            $"Bạn đã được phân công tiếp nhận đơn {order.OrderCode}. {reason}",
            cancellationToken);
    }

    public static async Task NotifyOrderCancelledAsync(
        INotificationService notifications, ShippingOrder order, long? driverUserId,
        InTransitIncident incident, string detailForCustomer, string detailForDriver,
        IReadOnlyList<long> previousReporters, CancellationToken cancellationToken)
    {
        await notifications.PublishOrderStatusAsync(order, driverUserId, cancellationToken);
        await notifications.NotifyCustomerAsync(order, CustomerEvent.IncidentResolved, cancellationToken, detailForCustomer);
        var drivers = driverUserId is { } holder ? previousReporters.Prepend(holder) : previousReporters;
        foreach (var userId in drivers)
        {
            await NotifyDriverDecisionAsync(
                notifications, userId, order, incident, "CancelOrder",
                "Đơn đã bị hủy do sự cố",
                $"Đơn {order.OrderCode} đã bị hủy bởi điều phối viên. {detailForDriver}",
                cancellationToken);
        }
    }

    public static async Task NotifyIncidentCancelledAsync(
        INotificationService notifications, ShippingOrder order, long? driverUserId,
        InTransitIncident incident, string reason, CancellationToken cancellationToken)
    {
        await notifications.NotifyCustomerAsync(
            order, CustomerEvent.IncidentResolved, cancellationToken, $"Báo cáo sự cố đã bị hủy. {reason}");

        await NotifyDriverDecisionAsync(
            notifications, driverUserId, order, incident, "Cancelled",
            "Báo cáo sự cố đã bị hủy",
            $"Báo cáo sự cố trên đơn {order.OrderCode} đã bị hủy. {reason}",
            cancellationToken);
    }

    private static Task NotifyDriverDecisionAsync(
        INotificationService notifications, long? driverUserId, ShippingOrder order,
        InTransitIncident incident, string decision, string title, string body, CancellationToken cancellationToken)
    {
        if (driverUserId is not { } userId)
            return Task.CompletedTask;

        var data = new Dictionary<string, string>
        {
            ["orderId"] = order.Id.ToString(CultureInfo.InvariantCulture),
            ["incidentId"] = incident.Id.ToString(CultureInfo.InvariantCulture),
            ["decision"] = decision,
        };
        return notifications.NotifyAsync(userId, new Notification("INCIDENT_DECIDED", title, body, data), cancellationToken);
    }
}

