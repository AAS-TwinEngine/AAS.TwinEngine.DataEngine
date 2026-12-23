using System.ComponentModel.DataAnnotations;
using System.Net;

using AAS.TwinEngine.DataEngine.Api.Shared.OpenApi;
using AAS.TwinEngine.DataEngine.Api.SubmodelRegistry.Handler;
using AAS.TwinEngine.DataEngine.Api.SubmodelRegistry.Requests;
using AAS.TwinEngine.DataEngine.Api.SubmodelRegistry.Responses;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Extensions;
using AAS.TwinEngine.DataEngine.ServiceConfiguration.Config;

using Asp.Versioning;

using Microsoft.AspNetCore.Mvc;

using NSwag.Annotations;

namespace AAS.TwinEngine.DataEngine.Api.SubmodelRegistry;

[ApiController]
[Route("submodel-descriptors")]
[OpenApiTags("Submodel Registry API")]
[ApiVersion(1)]
public class SubmodelDescriptorController(
    ILogger<SubmodelDescriptorController> logger,
    ISubmodelDescriptorHandler submodelDescriptorHandler)
    : ControllerBase
{
    /// <summary>
    /// Returns all Submodel Descriptors.
    /// </summary>
    /// <param name="limit">The maximum number of elements in the response array</param>
    /// <param name="cursor">A server-generated identifier retrieved from pagingMetadata that specifies from which position the result listing should continue</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <response code="200">Requested Submodel Descriptors</response>
    /// <response code="400">Bad Request, e.g.the request parameters of the format of the request body is wrong.</response>
    /// <response code="404">Not Found</response>
    /// <response code="500">Internal Server Error</response>

    [HttpGet]
    [OpenApiOperation("GetAllSubmodelDescriptors", "Returns all Submodel Descriptors", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(SubmodelDescriptorsDto), (int)HttpStatusCode.OK, Description = "Requested Submodel Descriptors")]
    public async Task<ActionResult<SubmodelDescriptorsDto>> GetAllSubmodelDescriptorsAsync(
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get All Submodel Descriptors");
        var request = new GetSubmodelDescriptorsRequest(limit, cursor);
        var response = await submodelDescriptorHandler.GetAllSubmodelDescriptors(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    [HttpGet("{submodelIdentifier}")]
    [OpenApiOperation("GetSubmodelDescriptorById", "Returns a specific Submodel Descriptor", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(SubmodelDescriptorDto), (int)HttpStatusCode.OK, Description = "Requested Submodel Descriptor")]
    public async Task<ActionResult<SubmodelDescriptorDto>> GetSubmodelDescriptorByIdAsync([FromRoute] string submodelIdentifier, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get Submodel Descriptor");
        var request = new GetSubmodelDescriptorRequest(submodelIdentifier);
        var response = await submodelDescriptorHandler.GetSubmodelDescriptorById(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }
}
