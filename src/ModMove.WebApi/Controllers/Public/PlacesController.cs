using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ModMove.Application.Features.Catalog.Queries.SearchPlaces;

namespace ModMove.WebApi.Controllers.Public;

// Anonymous like the landing page, and each new text costs one MapVina call of the shared daily quota (C3):
// per-IP limit, higher than auth because the form asks once per pause while typing.
[EnableRateLimiting(AuthRateLimit.PlacesPolicy)]
public sealed class PlacesController : ApiControllerBase
{
    /// <summary>Address suggestions with coordinates for the booking form (DECISIONS 3.4). 3 to 200 characters.</summary>
    [HttpGet("search")]
    public Task<IReadOnlyList<PlaceSuggestionResponse>> Search([FromQuery] string q, CancellationToken cancellationToken) =>
        Sender.Send(new SearchPlacesQuery(q ?? ""), cancellationToken);
}
