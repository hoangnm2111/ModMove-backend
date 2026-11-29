using ModMove.Application.Common;
using ModMove.Application.Common.Exceptions;
using ModMove.Application.Common.Interfaces;
using ModMove.Application.Common.Interfaces.Persistence;
using ModMove.Application.Common.Messaging;
using ModMove.Domain.Entities;
using ModMove.Domain.Enums;
using ModMove.Domain.Exceptions;

namespace ModMove.Application.Features.Refunds.Commands.RequestIncidentRefundDriverInfo;

internal sealed class RequestIncidentRefundDriverInfoCommandHandler(
    ICurrentUserService currentUser,
    IUserRepository users,
    IRefundRepository refunds,
    IShippingOrderRepository orders,
    IIncidentRepository incidents,
    IDriverProfileRepository driverProfiles,
    INotificationService notifications,
    IUnitOfWork unitOfWork) : ICommandHandler<RequestIncidentRefundDriverInfoCommand>
{
    public async Task Handle(RequestIncidentRefundDriverInfoCommand request, CancellationToken cancellationToken)
    {
        await currentUser.LoadUserAsync(users, cancellationToken);

        var refund = await refunds.GetOpenForIncidentAsync(request.IncidentId, cancellationToken)
            ?? throw new NotFoundException("IncidentRefund", request.IncidentId);
        var order = await orders.GetByIdAsync(refund.OrderId, cancellationToken)
            ?? throw new NotFoundException(nameof(ShippingOrder), refund.OrderId);

        // GB-41: cancellation refunds skip the Dispatcher even if the order has no driver.
        if (refund.SourceType == RefundSourceType.Cancellation)
            throw new DomainException("A cancellation refund goes straight to an Administrator.", "REFUND_NOT_FOR_DISPATCHER");

        var driverUserId = await ResolveDriverUserIdAsync(order, request.IncidentId, cancellationToken)
            ?? throw new DomainException("This order has no assigned driver.");

        refund.RequestDriverInfo(driverUserId, request.Note.Trim());
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await notifications.NotifyDriverInfoRequestedAsync(driverUserId, order, refund, cancellationToken);
    }

    private async Task<long?> ResolveDriverUserIdAsync(ShippingOrder order, long incidentId, CancellationToken cancellationToken)
    {
        if (order.DriverProfileId.HasValue)
        {
            var driverProfile = await driverProfiles.GetByIdAsync(order.DriverProfileId.Value, cancellationToken);
            if (driverProfile is not null)
                return driverProfile.UserId;
        }

        var incident = await incidents.GetByIdAsync(incidentId, cancellationToken);
        if (incident is not null)
        {
            var reporter = await users.GetByIdAsync(incident.ReportedBy, cancellationToken);
            if (reporter is { Role: UserRole.Driver })
                return reporter.Id;
        }

        return null;
    }
}
