using FluentValidation;

namespace ModMove.Application.Features.Refunds.Queries.GetDriverInfoRequests;

internal sealed class GetDriverInfoRequestsQueryValidator : AbstractValidator<GetDriverInfoRequestsQuery>
{
    public GetDriverInfoRequestsQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}
