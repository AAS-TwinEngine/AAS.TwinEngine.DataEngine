using System.ComponentModel.DataAnnotations;
using System.Net;

using AAS.TwinEngine.DataEngine.Api.AasRegistry.Handler;
using AAS.TwinEngine.DataEngine.Api.AasRegistry.Requests;
using AAS.TwinEngine.DataEngine.Api.AasRegistry.Responses;
using AAS.TwinEngine.DataEngine.Api.Shared.OpenApi;
using AAS.TwinEngine.DataEngine.Api.SubmodelRegistry.Responses;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Extensions;
using AAS.TwinEngine.DataEngine.ServiceConfiguration.Config;

using AasCore.Aas3_1;

using Asp.Versioning;

using Microsoft.AspNetCore.Mvc;

using NSwag.Annotations;

namespace AAS.TwinEngine.DataEngine.Api.AasRegistry;

[ApiController]
[Route("shell-descriptors")]
[OpenApiTags("Asset Administration Shell Registry API")]
[ApiVersion(1)]
public class ShellDescriptorController(
    ILogger<ShellDescriptorController> logger,
    IShellDescriptorHandler shellDescriptorHandler)
    : ControllerBase
{
    [HttpGet]
    [OpenApiOperation("GetAllAssetAdministrationShellDescriptors", "Returns all Asset Administration Shell Descriptors", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(ShellDescriptorsDto), (int)HttpStatusCode.OK, Description = "Requested Asset Administration Shell Descriptors")]
    public async Task<ActionResult<ShellDescriptorsDto>> GetAllShellDescriptorsAsync(
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] AssetKind? assetKind = null,
        [FromQuery] [StringLength(2048, MinimumLength = 1)] string? assetType = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get All ShellDescriptors");
        var request = new GetShellDescriptorsRequest(limit, cursor, assetKind, assetType);
        var response = await shellDescriptorHandler.GetAllShellDescriptors(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    [HttpGet("{aasIdentifier}")]
    [OpenApiOperation("GetAssetAdministrationShellDescriptorById", "Returns a specific Asset Administration Shell Descriptor", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(ShellDescriptorDto), (int)HttpStatusCode.OK, Description = "Requested Asset Administration Shell Descriptor")]
    public async Task<ActionResult<ShellDescriptorDto>> GetShellDescriptorByIdAsync([FromRoute] string aasIdentifier, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get ShellDescriptor");
        var request = new GetShellDescriptorRequest(aasIdentifier);
        var response = await shellDescriptorHandler.GetShellDescriptorById(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    [HttpGet("{aasIdentifier}/submodel-descriptors")]
    [OpenApiOperation("GetAllSubmodelDescriptorsThroughSuperpath", "Returns all Submodel Descriptors", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(SubmodelDescriptorsDto), (int)HttpStatusCode.OK, Description = "Requested Submodel Descriptors")]
    public async Task<ActionResult<SubmodelDescriptorsDto>> GetAllSubmodelDescriptorsByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get All Submodel Descriptors through superpath for AAS");
        var request = new GetSubmodelDescriptorsByAasRequest(aasIdentifier, limit, cursor);
        var response = await shellDescriptorHandler.GetAllSubmodelDescriptorsByAasId(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    [HttpGet("{aasIdentifier}/submodel-descriptors/{submodelIdentifier}")]
    [OpenApiOperation("GetSubmodelDescriptorByIdThroughSuperpath", "Returns a specific Submodel Descriptor", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(SubmodelDescriptorDto), (int)HttpStatusCode.OK, Description = "Requested Submodel Descriptor")]
    public async Task<ActionResult<SubmodelDescriptorDto>> GetSubmodelDescriptorByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get Submodel Descriptor through superpath for AAS");
        var request = new GetSubmodelDescriptorByAasRequest(aasIdentifier, submodelIdentifier);
        var response = await shellDescriptorHandler.GetSubmodelDescriptorByAasId(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }
}
