using System.Net;

using AAS.TwinEngine.DataEngine.Api.Shared;
using AAS.TwinEngine.DataEngine.Api.Shared.OpenApi;
using AAS.TwinEngine.DataEngine.Api.SubmodelRepository.Handler;
using AAS.TwinEngine.DataEngine.Api.SubmodelRepository.Requests;

using Asp.Versioning;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

using NSwag.Annotations;

namespace AAS.TwinEngine.DataEngine.Api.SubmodelRepository;

[ApiController]
[Route("serialization")]
[ApiVersion(1)]
[OpenApiTags("Serialization API")]
public class SerializationController(
    ILogger<SerializationController> logger,
    ISerializationHandler serializationHandler) : ControllerBase
{
    [HttpGet("")]
    [OpenApiOperation("GenerateSerializationByIds", "Returns an appropriate serialization based on the specified format (see SerializationFormat)", "The serialization format is selected through content negotiation using the Accept header. Supported media types are application/asset-administration-shell-package+xml (AASX package), application/json and application/xml. When no Accept header is sent, or when it only contains wildcards, an AASX package is returned.")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(FileStreamResult),
                          (int)HttpStatusCode.OK,
                          SerializationMediaTypes.AasxPackage,
                          SerializationMediaTypes.Json,
                          SerializationMediaTypes.Xml, Description = "Requested serialization based on SerializationFormat")]
    public async Task<ActionResult> SerializeAasxAsync(
        [FromQuery] string[] aasIds,
        [FromQuery] string[] submodelIds,
        [FromQuery] bool includeConceptDescriptions = true,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Start request to get appropriate serialization");

        var acceptHeader = Request?.Headers[HeaderNames.Accept].ToString();

        var request = new SerializationRequest(aasIds, submodelIds, includeConceptDescriptions, acceptHeader);

        var response = await serializationHandler.GetSerializationAsync(request, cancellationToken).ConfigureAwait(false);

        return response;
    }
}
