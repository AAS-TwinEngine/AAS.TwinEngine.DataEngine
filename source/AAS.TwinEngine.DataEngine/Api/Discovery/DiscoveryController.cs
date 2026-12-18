using System.ComponentModel.DataAnnotations;
using System.Net;

using AAS.TwinEngine.DataEngine.Api.Discovery.Handler;
using AAS.TwinEngine.DataEngine.Api.Discovery.Requests;
using AAS.TwinEngine.DataEngine.Api.Discovery.Responses;
using AAS.TwinEngine.DataEngine.Api.Shared.OpenApi;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Extensions;
using AAS.TwinEngine.DataEngine.ServiceConfiguration.Config;

using AasCore.Aas3_1;

using Asp.Versioning;

using Microsoft.AspNetCore.Mvc;

using NSwag.Annotations;

namespace AAS.TwinEngine.DataEngine.Api.Discovery;

[ApiController]
[Route("lookup")]
[ApiVersion(1)]
[OpenApiTags("Asset Administration Shell Basic Discovery API")]
public class DiscoveryController(
    ILogger<DiscoveryController> logger,
    IDiscoveryHandler discoveryHandler) : ControllerBase
{
    [HttpPost("shellsByAssetLink")]
    [OpenApiOperation("SearchAllAssetAdministrationShellIdsByAssetLink", "Returns a list of Asset Administration Shell ids linked to specific Asset identifiers", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ShellsByAssetLinkResponseDto), (int)HttpStatusCode.OK, Description = "Requested Asset Administration Shell ids")]
    public async Task<ActionResult<ShellsByAssetLinkResponseDto>> SearchShellsByAssetLinkAsync(
        [FromBody] AssetLinkDto[] assetLinks,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Start request to search shells by asset link");
        var request = new SearchShellsByAssetLinkRequest(assetLinks, limit, cursor);
        var response = await discoveryHandler.SearchShellsByAssetLinkAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    [HttpGet("shells/{aasIdentifier}")]
    [OpenApiOperation("GetAllAssetLinksById", "Returns a list of specific Asset identifiers based on an Asset Administration Shell id to edit discoverable content", "")]
    [IdtaErrorResponses(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(IList<SpecificAssetId>), (int)HttpStatusCode.OK, Description = "Requested specific Asset identifiers")]
    public async Task<ActionResult<IList<ISpecificAssetId>>> GetSpecificAssetIdByAasIdentifierAsync([FromRoute] string aasIdentifier, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Start request to specific asset identifiers by asset administration shell id");
        var request = new GetSpecificAssetIdByAasIdentifierRequest(aasIdentifier);
        var response = await discoveryHandler.GetSpecificAssetIdByAasIdentifierAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }
}
