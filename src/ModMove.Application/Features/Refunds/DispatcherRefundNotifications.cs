using System.Globalization;
using ModMove.Application.Common.Interfaces;
using ModMove.Domain.Entities;

namespace ModMove.Application.Features.Refunds;

/// <summary>What a Dispatcher's question on a refund tells the customer or the driver (UC-DIS-14, MSG60, GB-43, B17).</summary>
internal static class DispatcherRefundNotifications
{
    /// <summary>The customer of <paramref name="order"/> is asked <see cref="Refund.InfoRequestNote"/>; call after SaveChangesAsync.</summary>
    public static Task NotifyInfoRequestedAsync(
        this INotificationService notifications, ShippingOrder order, Refund refund, CancellationToken cancellationToken) =>
        notifications.NotifyAsync(order.CustomerId, new Notification(
            "REFUND_INFO_REQUESTED",
            "Cần bổ sung thông tin",
            refund.InfoRequestNote!,
            new Dictionary<string, string>
            {
                ["orderId"] = order.Id.ToString(CultureInfo.InvariantCulture),
                ["refundId"] = refund.Id.ToString(CultureInfo.InvariantCulture),
            }), cancellationToken);

    /// <summary>The targeted driver (<paramref name="driverUserId"/>) is asked <see cref="Refund.DriverInfoRequestNote"/>; call after SaveChangesAsync (UC-DIS-14, GB-43).</summary>
    public static Task NotifyDriverInfoRequestedAsync(
        this INotificationService notifications, long driverUserId, ShippingOrder order, Refund refund, CancellationToken cancellationToken) =>
        notifications.NotifyAsync(driverUserId, new Notification(
            "REFUND_INFO_REQUESTED",
            "Cần giải trình bổ sung",
            refund.DriverInfoRequestNote!,
            new Dictionary<string, string>
            {
                ["orderId"] = order.Id.ToString(CultureInfo.InvariantCulture),
                ["refundId"] = refund.Id.ToString(CultureInfo.InvariantCulture),
            }), cancellationToken);
}

