using ModMove.Application.Common;
using ModMove.Application.Common.Exceptions;
using ModMove.Application.Common.Interfaces;
using ModMove.Application.Common.Interfaces.Persistence;
using ModMove.Application.Common.Messaging;
using ModMove.Domain.Entities;

namespace ModMove.Application.Features.Refunds.Commands.ReplyToDriverInfoRequest;

internal sealed class ReplyToDriverInfoRequestCommandHandler(
    ICurrentUserService currentUser,
    IUserRepository users,
    IRefundRepository refunds,
    IShippingOrderRepository orders,
    INotificationService notifications,
    IFileStorage storage,
    IUnitOfWork unitOfWork) : ICommandHandler<ReplyToDriverInfoRequestCommand>
{
    public async Task Handle(ReplyToDriverInfoRequestCommand request, CancellationToken cancellationToken)
    {
        var driver = await currentUser.LoadUserAsync(users, cancellationToken);
        var refund = await refunds.GetByIdAsync(request.RefundId, cancellationToken)
            ?? throw new NotFoundException(nameof(Refund), request.RefundId);
        var order = await orders.GetByIdAsync(refund.OrderId, cancellationToken)
            ?? throw new NotFoundException(nameof(ShippingOrder), refund.OrderId);

        refund.ReplyByDriver(driver.Id, request.Reply.Trim(), request.PhotoUrls?.Select(storage.ToStoredUrl).ToList());
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await notifications.NotifyDispatchersAsync(
            "REFUND_INFO_REPLIED",
            $"Tài xế đã trả lời, đơn {order.OrderCode}",
            refund,
            cancellationToken);
    }
}
