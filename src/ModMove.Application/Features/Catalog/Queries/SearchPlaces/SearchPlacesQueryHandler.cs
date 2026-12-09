using ModMove.Application.Common.Interfaces;
using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.Catalog.Queries.SearchPlaces;

/// <summary>
/// Reads from the map provider (not the database), so this query has no SQL: it only asks <see cref="IPlaceSearch"/> and
/// shapes the answer for the apps.
/// </summary>
internal sealed class SearchPlacesQueryHandler(IPlaceSearch places)
    : IQueryHandler<SearchPlacesQuery, IReadOnlyList<PlaceSuggestionResponse>>
{
    public async Task<IReadOnlyList<PlaceSuggestionResponse>> Handle(SearchPlacesQuery request, CancellationToken cancellationToken)
    {
        var found = await places.SearchAsync(request.Query.Trim(), cancellationToken);
        return found.Select(p => new PlaceSuggestionResponse(p.Address, p.Latitude, p.Longitude)).ToList();
    }
}
