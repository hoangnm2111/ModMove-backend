using FluentValidation;

namespace ModMove.Application.Features.Refunds.Commands.RequestIncidentRefundDriverInfo;

internal sealed class RequestIncidentRefundDriverInfoCommandValidator : AbstractValidator<RequestIncidentRefundDriverInfoCommand>
{
    public RequestIncidentRefundDriverInfoCommandValidator()
    {
        RuleFor(x => x.IncidentId).GreaterThan(0);
        RuleFor(x => x.Note).NotEmpty().MaximumLength(CustomerRefundRules.MaxTextLength);
    }
}
