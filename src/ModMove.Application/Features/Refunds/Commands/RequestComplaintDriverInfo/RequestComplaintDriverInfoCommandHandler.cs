using ModMove.Application.Common;
using ModMove.Application.Common.Exceptions;
using ModMove.Application.Common.Interfaces;
using ModMove.Application.Common.Interfaces.Persistence;
using ModMove.Application.Common.Messaging;
using ModMove.Domain.Entities;
using ModMove.Domain.Enums;
using ModMove.Domain.Exceptions;

namespace ModMove.Application.Features.Refunds.Commands.RequestComplaintDriverInfo;

internal sealed class RequestComplaintDriverInfoCommandHandler(
    ICurrentUserService currentUser,
    IUserRepository users,
    IRepository<Refund> refunds,
    IShippingOrderRepository orders,
    IDriverProfileRepository driverProfiles,
    INotificationService notifications,
    IUnitOfWork unitOfWork) : ICommandHandler<RequestComplaintDriverInfoCommand>
{
    public async Task Handle(RequestComplaintDriverInfoCommand request, CancellationToken cancellationToken)
    {
        await currentUser.LoadUserAsync(users, cancellationToken);

        var refund = await refunds.GetByIdAsync(request.ComplaintId, cancellationToken)
            ?? throw new NotFoundException("Refund", request.ComplaintId);

        if (refund.SourceType != RefundSourceType.Complaint)
            throw new NotFoundException("Refund", request.ComplaintId);

        var order = await orders.GetByIdAsync(refund.OrderId, cancellationToken)
            ?? throw new NotFoundException(nameof(ShippingOrder), refund.OrderId);

        if (order.DriverProfileId is null)
            throw new DomainException("This order has no assigned driver.");

        var driverProfile = await driverProfiles.GetByIdAsync(order.DriverProfileId.Value, cancellationToken)
            ?? throw new DomainException("This order has no assigned driver.");

        refund.RequestDriverInfo(driverProfile.UserId, request.Note.Trim());
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await notifications.NotifyDriverInfoRequestedAsync(driverProfile.UserId, order, refund, cancellationToken);
    }
}
