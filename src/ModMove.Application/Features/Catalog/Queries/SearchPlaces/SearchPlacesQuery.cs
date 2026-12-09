using ModMove.Application.Common.Messaging;

namespace ModMove.Application.Features.Catalog.Queries.SearchPlaces;

/// <summary>Address suggestions for the booking form (DECISIONS 3.4): anonymous like the landing page, MapVina on the server.</summary>
public sealed record SearchPlacesQuery(string Query) : IQuery<IReadOnlyList<PlaceSuggestionResponse>>;

public sealed record PlaceSuggestionResponse(string Address, decimal Lat, decimal Lng);
