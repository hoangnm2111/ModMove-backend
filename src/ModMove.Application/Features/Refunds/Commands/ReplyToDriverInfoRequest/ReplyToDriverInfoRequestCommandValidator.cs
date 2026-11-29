using FluentValidation;
using ModMove.Application.Common.Interfaces;

namespace ModMove.Application.Features.Refunds.Commands.ReplyToDriverInfoRequest;

internal sealed class ReplyToDriverInfoRequestCommandValidator : AbstractValidator<ReplyToDriverInfoRequestCommand>
{
    public ReplyToDriverInfoRequestCommandValidator(IFileStorage storage)
    {
        RuleFor(x => x.RefundId).GreaterThan(0);
        RuleFor(x => x.Reply).NotEmpty().MaximumLength(CustomerRefundRules.MaxTextLength);
        RuleFor(x => x.PhotoUrls).ValidDriverEvidence(storage);
    }
}
