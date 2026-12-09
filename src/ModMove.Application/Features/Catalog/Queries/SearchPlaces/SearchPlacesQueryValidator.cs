using FluentValidation;

namespace ModMove.Application.Features.Catalog.Queries.SearchPlaces;

internal sealed class SearchPlacesQueryValidator : AbstractValidator<SearchPlacesQuery>
{
    public const int MinLength = 3;
    public const int MaxLength = 200;

    public SearchPlacesQueryValidator() =>
        RuleFor(x => x.Query).NotEmpty().Must(q => q.Trim().Length >= MinLength)
            .WithMessage($"Type at least {MinLength} characters.")
            .MaximumLength(MaxLength);
}
