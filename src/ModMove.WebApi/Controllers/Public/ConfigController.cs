using Microsoft.AspNetCore.Mvc;
using ModMove.Application.Features.Catalog.Queries.GetPublicConfig;

namespace ModMove.WebApi.Controllers.Public;

public sealed class ConfigController : ApiControllerBase
{
    /// <summary>
    /// Loading fee, driver deposit, matching radius and the fixed business limits, so the web and the apps never hard-code them.
    /// No sign-in needed. Very short cache: the Administrator can change these values and the driver app re-reads them
    /// every few seconds (arrival radius, GB-52), so a change reaches drivers without a restart or a new build.
    /// </summary>
    [HttpGet]
    [ResponseCache(Duration = 5, Location = ResponseCacheLocation.Any)]
    public Task<PublicConfigResponse> Get(CancellationToken cancellationToken) =>
        Sender.Send(new GetPublicConfigQuery(), cancellationToken);
}
