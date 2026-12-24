using System.Net;

using AAS.TwinEngine.DataEngine.Api.Description.Handler;
using AAS.TwinEngine.DataEngine.Api.Description.Responses;
using AAS.TwinEngine.DataEngine.Api.Shared.OpenApi;

using Asp.Versioning;

using Microsoft.AspNetCore.Mvc;

using NSwag.Annotations;

namespace AAS.TwinEngine.DataEngine.Api.Description;

[ApiController]
[Route("description")]
[OpenApiTags("Description API")]
[ApiVersion(1)]
public class DescriptionController(
    ILogger<DescriptionController> logger,
    IDescriptionHandler descriptionHandler) : ControllerBase
{
    [HttpGet("")]
    [OpenApiOperation("GetSelfDescription", "Returns the self-describing information of a network resource (ServiceDescription)", "")]
    [IdtaErrorResponses(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ServiceDescriptionDto), (int)HttpStatusCode.OK, Description = "Requested Description")]
    public ActionResult<ServiceDescriptionDto> GetDescriptor(CancellationToken cancellationToken)
    {
        logger.LogInformation("Get Description");

        var response = descriptionHandler.GetDescriptor(cancellationToken);

        return Ok(response);
    }
}
