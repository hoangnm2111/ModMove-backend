using FluentValidation;

namespace ModMove.Application.Features.Refunds.Commands.ProposeIncidentRefundResolution;

internal sealed class ProposeIncidentRefundResolutionCommandValidator : AbstractValidator<ProposeIncidentRefundResolutionCommand>
{
    public ProposeIncidentRefundResolutionCommandValidator()
    {
        RuleFor(x => x.IncidentId).GreaterThan(0);
        RuleFor(x => x.Amount).ValidProposedAmount();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(CustomerRefundRules.MaxTextLength);
    }
}

