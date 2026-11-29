using FluentValidation;

namespace ModMove.Application.Features.Refunds.Commands.RequestComplaintDriverInfo;

internal sealed class RequestComplaintDriverInfoCommandValidator : AbstractValidator<RequestComplaintDriverInfoCommand>
{
    public RequestComplaintDriverInfoCommandValidator()
    {
        RuleFor(x => x.ComplaintId).GreaterThan(0);
        RuleFor(x => x.Note).NotEmpty().MaximumLength(CustomerRefundRules.MaxTextLength);
    }
}
