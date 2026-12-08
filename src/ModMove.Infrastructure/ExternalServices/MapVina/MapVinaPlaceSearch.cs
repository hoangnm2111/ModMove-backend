using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using ModMove.Application.Common.Interfaces;
using ModMove.Domain.Exceptions;

namespace ModMove.Infrastructure.ExternalServices.MapVina;

/// <summary>
/// Address suggestions from MapVina Search v2 (the same service that later turns the address into the point of the order, so
/// the label the customer picks and the point the server uses agree). The key travels in the query string: never log a URL.
/// Answers are kept 10 minutes, and the search stops when the key's daily allowance runs low (<see cref="PlaceSearchBudget"/>).
/// </summary>
public sealed class MapVinaPlaceSearch(HttpClient http, MapVinaOptions options, IMemoryCache cache, PlaceSearchBudget budget) : IPlaceSearch
{
    public const int MaxSuggestions = 6;
    public static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);
    private const string SearchUrl = "https://maps.mapvina.com/api/v2/place/textsearch/json";

    public async Task<IReadOnlyList<PlaceSuggestion>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        // Case and spaces do not change what the customer means; diacritics do, so they stay.
        var key = "mapvina:places:" + string.Join(' ', query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        if (cache.TryGetValue(key, out IReadOnlyList<PlaceSuggestion>? hit))
            return hit!;

        if (!budget.HasRoom())
            throw new DomainException("Address suggestions are paused to keep today's map allowance for fare estimates.", "PLACE_SEARCH_UNAVAILABLE");

        using var response = await http.GetAsync(
            $"{SearchUrl}?language=vi&query={Uri.EscapeDataString(query)}&key={Uri.EscapeDataString(options.ApiKey)}", cancellationToken);
        response.EnsureSuccessStatusCode(); // its message has the status code only, not the URL with the key
        RecordBudget(response);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var status = json.RootElement.TryGetProperty("status", out var s) ? s.GetString() : null;
        if (status is not ("OK" or "ZERO_RESULTS"))
            throw new InvalidOperationException($"MapVina place search failed with status {status}.");

        var suggestions = status == "OK" && json.RootElement.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array
            ? Parse(results)
            : [];
        cache.Set(key, suggestions, CacheTtl);
        return suggestions;
    }

    private static List<PlaceSuggestion> Parse(JsonElement results)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<PlaceSuggestion>();
        foreach (var item in results.EnumerateArray())
        {
            if (!item.TryGetProperty("geometry", out var geometry) || !geometry.TryGetProperty("location", out var location)
                || !location.TryGetProperty("lat", out var lat) || !location.TryGetProperty("lng", out var lng))
                continue;
            var address = LabelOf(Text(item, "name"), Text(item, "formatted_address"));
            if (address.Length == 0 || !seen.Add(address))
                continue;
            list.Add(new PlaceSuggestion(address, lat.GetDecimal(), lng.GetDecimal()));
            if (list.Count == MaxSuggestions)
                break;
        }
        return list;
    }

    /// <summary>"Place name, full address", without repeating the name when the address already starts with it.</summary>
    public static string LabelOf(string name, string address)
    {
        if (address.Length == 0)
            return name;
        return name.Length == 0 || address.StartsWith(name, StringComparison.OrdinalIgnoreCase) ? address : $"{name}, {address}";
    }

    private static string Text(JsonElement item, string property) =>
        item.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";

    private void RecordBudget(HttpResponseMessage response)
    {
        if (TryHeader(response, "X-RateLimit-Remaining-Day", out var remaining))
            budget.Record(remaining, TryHeader(response, "RateLimit-Reset", out var reset) ? reset : 3600);
    }

    private static bool TryHeader(HttpResponseMessage response, string name, out int value)
    {
        value = 0;
        return response.Headers.TryGetValues(name, out var values) && int.TryParse(values.FirstOrDefault(), out value);
    }
}
