using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json.Nodes;

using AAS.TwinEngine.DataEngine.Api.Shared;
using AAS.TwinEngine.DataEngine.Api.Shared.OpenApi;
using AAS.TwinEngine.DataEngine.Api.Shared.Results;
using AAS.TwinEngine.DataEngine.Api.SubmodelRepository.Handler;
using AAS.TwinEngine.DataEngine.Api.SubmodelRepository.Requests;
using AAS.TwinEngine.DataEngine.Api.SubmodelRepository.Responses;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Extensions;
using AAS.TwinEngine.DataEngine.ServiceConfiguration.Config;

using AasCore.Aas3_1;

using Asp.Versioning;

using Microsoft.AspNetCore.Mvc;

using NSwag.Annotations;

using ContentModifier = AAS.TwinEngine.DataEngine.Api.Shared.ContentModifiers.Content;

namespace AAS.TwinEngine.DataEngine.Api.SubmodelRepository;

[ApiController]
[Route("submodels")]
[ApiVersion(1)]
[OpenApiTags("Submodel Repository API")]
public class SubmodelRepositoryController(
    ILogger<SubmodelRepositoryController> logger,
    ISubmodelRepositoryHandler submodelRepositoryHandler)
    : ControllerBase
{
    [HttpGet]
    [OpenApiOperation("GetAllSubmodels", "Returns all Submodels", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(SubmodelsDto), StatusCodes.Status200OK, Description = "Requested Submodels")]
    public async Task<ActionResult<SubmodelsDto>> GetAllSubmodelsAsync(
        [FromQuery] [StringLength(3072, MinimumLength = 1)] string? semanticId = null,
        [FromQuery] string? idShort = null,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] Level level = Level.deep,
        [FromQuery] Extent extent = Extent.withoutBlobValue,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get All Submodels");

        var request = new GetAllSubmodelsRequest(semanticId, idShort, limit, cursor, level, extent);

        var response = await submodelRepositoryHandler
            .GetAllSubmodels(request, cancellationToken)
            .ConfigureAwait(false);

        return Ok(response);
    }

    [HttpGet("{submodelIdentifier}")]
    [OpenApiOperation("GetSubmodelById", "Returns a specific Submodel", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(Submodel), (int)HttpStatusCode.OK, Description = "Requested Submodel")]
    public async Task<ActionResult<JsonObject>> GetSubmodelAsync(
        [FromRoute] string submodelIdentifier,
        [FromQuery] Level level = Level.deep,
        [FromQuery] Extent extent = Extent.withoutBlobValue,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get Submodel");
        var request = new GetSubmodelRequest(submodelIdentifier, level, extent);
        var response = await submodelRepositoryHandler.GetSubmodel(request, cancellationToken).ConfigureAwait(false);
        return Ok(Jsonization.Serialize.ToJsonObject(response));
    }

    [HttpGet("{submodelIdentifier}/submodel-elements")]
    [OpenApiOperation("GetAllSubmodelElements", "Returns all submodel elements including their hierarchy", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(SubmodelElementsDto), StatusCodes.Status200OK, Description = "List of found submodel elements")]
    public async Task<ActionResult<SubmodelElementsDto>> GetAllSubmodelElementsAsync(
        [FromRoute] string submodelIdentifier,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] Level level = Level.deep,
        [FromQuery] Extent extent = Extent.withoutBlobValue,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get All Submodel Elements");
        var request = new GetAllSubmodelElementsRequest(submodelIdentifier, limit, cursor, level, extent);
        var response = await submodelRepositoryHandler.GetAllSubmodelElements(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    [HttpGet("{submodelIdentifier}/submodel-elements/{idShortPath}")]
    [OpenApiOperation("GetSubmodelElementByPath_SubmodelRepo", "Returns a specific submodel element from the Submodel at a specified path", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(ISubmodelElement), (int)HttpStatusCode.OK, Description = "Requested submodel element")]
    public async Task<ActionResult<JsonObject>> GetSubmodelElementAsync(
        [FromRoute] string submodelIdentifier,
        [FromRoute] string idShortPath,
        [FromQuery] Level level = Level.deep,
        [FromQuery] Extent extent = Extent.withoutBlobValue,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get Submodel Element");
        var request = new GetSubmodelElementRequest(submodelIdentifier, idShortPath, level, extent);
        var response = await submodelRepositoryHandler.GetSubmodelElement(request, cancellationToken).ConfigureAwait(false);
        return Ok(Jsonization.Serialize.ToJsonObject(response));
    }

    [HttpGet("{submodelIdentifier}/submodel-elements/{idShortPath}/attachment")]
    [OpenApiOperation("GetFileByPath_SubmodelRepo", "Downloads file content from a specific submodel element from the Submodel at a specified path", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status405MethodNotAllowed, StatusCodes.Status500InternalServerError)]
    [IdtaResponseDescription(StatusCodes.Status405MethodNotAllowed, "Method not allowed - Download only valid for File submodel element")]
    [ProducesResponseType(typeof(FileResult), (int)HttpStatusCode.OK, Description = "Requested file")]
    public async Task<IActionResult> GetFileAttachmentAsync(
        [FromRoute] string submodelIdentifier,
        [FromRoute] string idShortPath,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get File Attachment");
        var request = new GetSubmodelElementRequest(submodelIdentifier, idShortPath);
        var attachment = await submodelRepositoryHandler.GetFileAttachment(request, cancellationToken).ConfigureAwait(false);
        return new FileContentStreamResult(attachment, ContentDispositionType.attachment);
    }

    [HttpGet("$metadata")]
    [OpenApiOperation("GetAllSubmodels-Metadata", "Returns the metadata attributes of all Submodels", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), StatusCodes.Status200OK, Description = "Requested Submodels")]
    public Task<ActionResult<PagedContentDto>> GetAllSubmodelsMetadataAsync(
        [FromQuery] [StringLength(3072, MinimumLength = 1)] string? semanticId = null,
        [FromQuery] string? idShort = null,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] [Description("Not supported for the Metadata content modifier; a request that contains it is rejected (DataEngine extension, not part of the IDTA operation).")] Level? level = null,
        [FromQuery] [Description("Only withoutBlobValue is supported for the Metadata content modifier (DataEngine extension, not part of the IDTA operation).")] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetAllSubmodelsContentAsync(new GetAllSubmodelsRequest(semanticId, idShort, limit, cursor, level, extent), ContentModifier.Metadata, cancellationToken);

    [HttpGet("$value")]
    [OpenApiOperation("GetAllSubmodels-ValueOnly", "Returns all Submodels in their ValueOnly representation", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), StatusCodes.Status200OK, Description = "Requested Submodels")]
    public Task<ActionResult<PagedContentDto>> GetAllSubmodelsValueOnlyAsync(
        [FromQuery] [StringLength(3072, MinimumLength = 1)] string? semanticId = null,
        [FromQuery] string? idShort = null,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        [FromQuery] [DefaultValue(Extent.withoutBlobValue)] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetAllSubmodelsContentAsync(new GetAllSubmodelsRequest(semanticId, idShort, limit, cursor, level, extent), ContentModifier.Value, cancellationToken);

    [HttpGet("$reference")]
    [OpenApiOperation("GetAllSubmodels-Reference", "Returns the References for all Submodels", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), StatusCodes.Status200OK, Description = "References of the requested Submodels")]
    public Task<ActionResult<PagedContentDto>> GetAllSubmodelsReferenceAsync(
        [FromQuery] [StringLength(3072, MinimumLength = 1)] string? semanticId = null,
        [FromQuery] string? idShort = null,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] [IdtaAllowedValues("core")] [DefaultValue(Level.core)] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetAllSubmodelsContentAsync(new GetAllSubmodelsRequest(semanticId, idShort, limit, cursor, level, null), ContentModifier.Reference, cancellationToken);

    [HttpGet("$path")]
    [OpenApiOperation("GetAllSubmodels-Path", "Returns all Submodels in the Path notation", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), StatusCodes.Status200OK, Description = "Requested Submodels")]
    public Task<ActionResult<PagedContentDto>> GetAllSubmodelsPathAsync(
        [FromQuery] [StringLength(3072, MinimumLength = 1)] string? semanticId = null,
        [FromQuery] string? idShort = null,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetAllSubmodelsContentAsync(new GetAllSubmodelsRequest(semanticId, idShort, limit, cursor, level, null), ContentModifier.Path, cancellationToken);

    [HttpGet("{submodelIdentifier}/$metadata")]
    [OpenApiOperation("GetSubmodelById-Metadata", "Returns the metadata attributes of a specific Submodel", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(Submodel), (int)HttpStatusCode.OK, Description = "Requested Submodel in the metadata representation")]
    public Task<ActionResult<JsonNode>> GetSubmodelMetadataAsync(
        [FromRoute] string submodelIdentifier,
        [FromQuery] [Description("Not supported for the Metadata content modifier; a request that contains it is rejected (DataEngine extension, not part of the IDTA operation).")] Level? level = null,
        [FromQuery] [Description("Only withoutBlobValue is supported for the Metadata content modifier (DataEngine extension, not part of the IDTA operation).")] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelContentAsync(new GetSubmodelRequest(submodelIdentifier, level, extent), ContentModifier.Metadata, cancellationToken);

    [HttpGet("{submodelIdentifier}/$value")]
    [OpenApiOperation("GetSubmodelById-ValueOnly", "Returns a specific Submodel in the ValueOnly representation", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(object), (int)HttpStatusCode.OK, Description = "Requested Submodel")]
    public Task<ActionResult<JsonNode>> GetSubmodelValueOnlyAsync(
        [FromRoute] string submodelIdentifier,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        [FromQuery] [DefaultValue(Extent.withoutBlobValue)] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelContentAsync(new GetSubmodelRequest(submodelIdentifier, level, extent), ContentModifier.Value, cancellationToken);

    [HttpGet("{submodelIdentifier}/$reference")]
    [OpenApiOperation("GetSubmodelById-Reference", "Returns the Reference of a specific Submodel", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(Reference), (int)HttpStatusCode.OK, Description = "Requested Submodel")]
    public Task<ActionResult<JsonNode>> GetSubmodelReferenceAsync(
        [FromRoute] string submodelIdentifier,
        [FromQuery] [IdtaAllowedValues("core")] [Description("Only core is supported for the Reference content modifier (DataEngine extension, not part of the IDTA operation).")] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelContentAsync(new GetSubmodelRequest(submodelIdentifier, level, null), ContentModifier.Reference, cancellationToken);

    [HttpGet("{submodelIdentifier}/$path")]
    [OpenApiOperation("GetSubmodelById-Path", "Returns a specific Submodel in the Path notation", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(string[]), (int)HttpStatusCode.OK, Description = "Requested Submodel")]
    public Task<ActionResult<JsonNode>> GetSubmodelPathAsync(
        [FromRoute] string submodelIdentifier,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelContentAsync(new GetSubmodelRequest(submodelIdentifier, level, null), ContentModifier.Path, cancellationToken);

    [HttpGet("{submodelIdentifier}/submodel-elements/$metadata")]
    [OpenApiOperation("GetAllSubmodelElements-Metadata_SubmodelRepo", "Returns the metadata attributes of all submodel elements including their hierarchy", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), StatusCodes.Status200OK, Description = "List of found submodel elements")]
    public Task<ActionResult<PagedContentDto>> GetAllSubmodelElementsMetadataAsync(
        [FromRoute] string submodelIdentifier,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] [Description("Not supported for the Metadata content modifier; a request that contains it is rejected (DataEngine extension, not part of the IDTA operation).")] Level? level = null,
        [FromQuery] [Description("Only withoutBlobValue is supported for the Metadata content modifier (DataEngine extension, not part of the IDTA operation).")] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetAllSubmodelElementsContentAsync(new GetAllSubmodelElementsRequest(submodelIdentifier, limit, cursor, level, extent), ContentModifier.Metadata, cancellationToken);

    [HttpGet("{submodelIdentifier}/submodel-elements/$value")]
    [OpenApiOperation("GetAllSubmodelElements-ValueOnly_SubmodelRepo", "Returns all submodel elements including their hierarchy in the ValueOnly representation", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), StatusCodes.Status200OK, Description = "List of found submodel elements")]
    public Task<ActionResult<PagedContentDto>> GetAllSubmodelElementsValueOnlyAsync(
        [FromRoute] string submodelIdentifier,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        [FromQuery] [DefaultValue(Extent.withoutBlobValue)] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetAllSubmodelElementsContentAsync(new GetAllSubmodelElementsRequest(submodelIdentifier, limit, cursor, level, extent), ContentModifier.Value, cancellationToken);

    [HttpGet("{submodelIdentifier}/submodel-elements/$reference")]
    [OpenApiOperation("GetAllSubmodelElements-Reference_SubmodelRepo", "Returns the References of all submodel elements", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), StatusCodes.Status200OK, Description = "List of found submodel elements")]
    public Task<ActionResult<PagedContentDto>> GetAllSubmodelElementsReferenceAsync(
        [FromRoute] string submodelIdentifier,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] [IdtaAllowedValues("core")] [DefaultValue(Level.core)] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetAllSubmodelElementsContentAsync(new GetAllSubmodelElementsRequest(submodelIdentifier, limit, cursor, level, null), ContentModifier.Reference, cancellationToken);

    [HttpGet("{submodelIdentifier}/submodel-elements/$path")]
    [OpenApiOperation("GetAllSubmodelElements-Path_SubmodelRepo", "Returns all submodel elements including their hierarchy in the Path notation", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), StatusCodes.Status200OK, Description = "List of found submodel elements in the Path notation")]
    public Task<ActionResult<PagedContentDto>> GetAllSubmodelElementsPathAsync(
        [FromRoute] string submodelIdentifier,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetAllSubmodelElementsContentAsync(new GetAllSubmodelElementsRequest(submodelIdentifier, limit, cursor, level, null), ContentModifier.Path, cancellationToken);

    [HttpGet("{submodelIdentifier}/submodel-elements/{idShortPath}/$metadata")]
    [OpenApiOperation("GetSubmodelElementByPath-Metadata_SubmodelRepo", "Returns the matadata attributes of a specific submodel element from the Submodel at a specified path", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(ISubmodelElement), (int)HttpStatusCode.OK, Description = "Metadata attributes of the requested submodel element")]
    public Task<IActionResult> GetSubmodelElementMetadataAsync(
        [FromRoute] string submodelIdentifier,
        [FromRoute] string idShortPath,
        [FromQuery] [Description("Not supported for the Metadata content modifier; a request that contains it is rejected (DataEngine extension, not part of the IDTA operation).")] Level? level = null,
        [FromQuery] [Description("Only withoutBlobValue is supported for the Metadata content modifier (DataEngine extension, not part of the IDTA operation).")] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelElementContentAsync(new GetSubmodelElementRequest(submodelIdentifier, idShortPath, level, extent), ContentModifier.Metadata, cancellationToken);

    [HttpGet("{submodelIdentifier}/submodel-elements/{idShortPath}/$value")]
    [OpenApiOperation("GetSubmodelElementByPath-ValueOnly_SubmodelRepo", "Returns a specific submodel element from the Submodel at a specified path in the ValueOnly representation", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(object), (int)HttpStatusCode.OK, Description = "Requested submodel element")]
    public Task<IActionResult> GetSubmodelElementValueOnlyAsync(
        [FromRoute] string submodelIdentifier,
        [FromRoute] string idShortPath,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        [FromQuery] [DefaultValue(Extent.withoutBlobValue)] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelElementContentAsync(new GetSubmodelElementRequest(submodelIdentifier, idShortPath, level, extent), ContentModifier.Value, cancellationToken);

    [HttpGet("{submodelIdentifier}/submodel-elements/{idShortPath}/$reference")]
    [OpenApiOperation("GetSubmodelElementByPath-Reference_SubmodelRepo", "Returns the Referene of a specific submodel element from the Submodel at a specified path", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(Reference), (int)HttpStatusCode.OK, Description = "Requested submodel element")]
    public Task<IActionResult> GetSubmodelElementReferenceAsync(
        [FromRoute] string submodelIdentifier,
        [FromRoute] string idShortPath,
        [FromQuery] [IdtaAllowedValues("core")] [Description("Only core is supported for the Reference content modifier (DataEngine extension, not part of the IDTA operation).")] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelElementContentAsync(new GetSubmodelElementRequest(submodelIdentifier, idShortPath, level, null), ContentModifier.Reference, cancellationToken);

    [HttpGet("{submodelIdentifier}/submodel-elements/{idShortPath}/$path")]
    [OpenApiOperation("GetSubmodelElementByPath-Path_SubmodelRepo", "Returns a specific submodel element from the Submodel at a specified path in the Path notation", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(string[]), (int)HttpStatusCode.OK, Description = "Requested submodel element")]
    public Task<IActionResult> GetSubmodelElementPathAsync(
        [FromRoute] string submodelIdentifier,
        [FromRoute] string idShortPath,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelElementContentAsync(new GetSubmodelElementRequest(submodelIdentifier, idShortPath, level, null), ContentModifier.Path, cancellationToken);

    private async Task<ActionResult<PagedContentDto>> GetAllSubmodelsContentAsync(GetAllSubmodelsRequest request, ContentModifier content, CancellationToken cancellationToken)
    {
        logger.LogInformation("Get All Submodels with Content={Content}", content);
        var response = await submodelRepositoryHandler.GetAllSubmodelsContent(request, content, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    private async Task<ActionResult<JsonNode>> GetSubmodelContentAsync(GetSubmodelRequest request, ContentModifier content, CancellationToken cancellationToken)
    {
        logger.LogInformation("Get Submodel with Content={Content}", content);
        var response = await submodelRepositoryHandler.GetSubmodelContent(request, content, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    private async Task<ActionResult<PagedContentDto>> GetAllSubmodelElementsContentAsync(GetAllSubmodelElementsRequest request, ContentModifier content, CancellationToken cancellationToken)
    {
        logger.LogInformation("Get All Submodel Elements with Content={Content}", content);
        var response = await submodelRepositoryHandler.GetAllSubmodelElementsContent(request, content, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    private async Task<IActionResult> GetSubmodelElementContentAsync(GetSubmodelElementRequest request, ContentModifier content, CancellationToken cancellationToken)
    {
        logger.LogInformation("Get Submodel Element with Content={Content}", content);
        var response = await submodelRepositoryHandler.GetSubmodelElementContent(request, content, cancellationToken).ConfigureAwait(false);

        // A ValueOnly property without value serializes to JSON null, which Ok() would turn into 204.
        return new JsonResult(response);
    }
}
