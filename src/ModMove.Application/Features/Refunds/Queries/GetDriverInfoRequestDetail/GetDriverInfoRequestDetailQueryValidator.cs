using FluentValidation;

namespace ModMove.Application.Features.Refunds.Queries.GetDriverInfoRequestDetail;

internal sealed class GetDriverInfoRequestDetailQueryValidator : AbstractValidator<GetDriverInfoRequestDetailQuery>
{
    public GetDriverInfoRequestDetailQueryValidator()
    {
        RuleFor(x => x.RefundId).GreaterThan(0);
    }
}
