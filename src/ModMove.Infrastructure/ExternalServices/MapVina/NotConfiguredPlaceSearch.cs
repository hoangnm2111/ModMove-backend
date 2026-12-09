using ModMove.Application.Common.Interfaces;

namespace ModMove.Infrastructure.ExternalServices.MapVina;

/// <summary>Stands in when MapVina:ApiKey is not set: the suggestions answer "unavailable" and the apps use their own fallback.</summary>
public sealed class NotConfiguredPlaceSearch : IPlaceSearch
{
    public Task<IReadOnlyList<PlaceSuggestion>> SearchAsync(string query, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("MapVina is not configured: set MapVina:ApiKey in appsettings.Development.json.");
}
