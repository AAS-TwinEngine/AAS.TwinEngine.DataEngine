using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json.Nodes;

using AAS.TwinEngine.DataEngine.Api.AasRepository.Handler;
using AAS.TwinEngine.DataEngine.Api.AasRepository.Requests;
using AAS.TwinEngine.DataEngine.Api.AasRepository.Responses;
using AAS.TwinEngine.DataEngine.Api.Shared;
using AAS.TwinEngine.DataEngine.Api.Shared.OpenApi;
using AAS.TwinEngine.DataEngine.Api.Shared.Results;
using AAS.TwinEngine.DataEngine.Api.SubmodelRepository.Requests;
using AAS.TwinEngine.DataEngine.Api.SubmodelRepository.Responses;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Extensions;
using AAS.TwinEngine.DataEngine.ServiceConfiguration.Config;

using AasCore.Aas3_1;
using Asp.Versioning;

using Microsoft.AspNetCore.Mvc;

using NSwag.Annotations;

using ContentModifier = AAS.TwinEngine.DataEngine.Api.Shared.ContentModifiers.Content;

namespace AAS.TwinEngine.DataEngine.Api.AasRepository;

[ApiController]
[Route("shells")]
[OpenApiTags("Asset Administration Shell Repository API")]
[ApiVersion(1)]
public class AasRepositoryController(
    ILogger<AasRepositoryController> logger,
    IAasRepositoryHandler aasRepositoryHandler) : ControllerBase
{
    [HttpGet]
    [OpenApiOperation("GetAllAssetAdministrationShells", "Returns all Asset Administration Shells", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(ShellsDto), (int)HttpStatusCode.OK, Description = "Requested Asset Administration Shells")]
    public async Task<ActionResult<ShellsDto>> GetShellsByAssetIdAsync(
        [FromQuery] string[]? assetIds = null,
        [FromQuery] string? idShort = null,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Start request to get shells (assetIds/idShort filters)");
        var request = new GetShellsByAssetIdsRequest(assetIds, idShort, limit, cursor);
        var response = await aasRepositoryHandler.GetShellsByAssetIdsAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    [HttpGet("{aasIdentifier}")]
    [OpenApiOperation("GetAssetAdministrationShellById", "Returns a specific Asset Administration Shell", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(AssetAdministrationShell), (int)HttpStatusCode.OK, Description = "Requested Asset Administration Shell")]
    public async Task<ActionResult<JsonObject>> GetShellByIdAsync([FromRoute] string aasIdentifier, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Start request to get shell");
        var request = new GetShellRequest(aasIdentifier);
        var response = await aasRepositoryHandler.GetShellByIdAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(Jsonization.Serialize.ToJsonObject(response));
    }

    [HttpGet("{aasIdentifier}/asset-information")]
    [OpenApiOperation("GetAssetInformation_AasRepository", "Returns the Asset Information", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(IAssetInformation), (int)HttpStatusCode.OK, Description = "Requested Asset Information")]
    public async Task<ActionResult<JsonObject>> GetAssetInformationByIdAsync([FromRoute] string aasIdentifier, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Start request to get asset information");
        var request = new GetAssetInformationRequest(aasIdentifier);
        var response = await aasRepositoryHandler.GetAssetInformationByIdAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(Jsonization.Serialize.ToJsonObject(response));
    }

    [HttpGet("{aasIdentifier}/asset-information/thumbnail")]
    [OpenApiOperation("GetThumbnail_AasRepository", "", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(FileStreamResult), (int)HttpStatusCode.OK, Description = "The thumbnail of the Asset Information.")]
    public async Task<IActionResult> GetThumbnailAsync([FromRoute] string aasIdentifier, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Start request to get thumbnail");
        var request = new GetThumbnailRequest(aasIdentifier);
        var response = await aasRepositoryHandler.GetThumbnailAsync(request, cancellationToken).ConfigureAwait(false);

        return new FileContentStreamResult(response, ContentDispositionType.inline);
    }

    [HttpGet("{aasIdentifier}/submodel-refs")]
    [OpenApiOperation("GetAllSubmodelReferences_AasRepository", "Returns all submodel references", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(SubmodelRefDto), (int)HttpStatusCode.OK, Description = "Requested submodel references")]
    public async Task<ActionResult<JsonObject>> GetSubmodelRefByIdAsync(
        [FromRoute] string aasIdentifier,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Start request to get submodel-refs for shell");
        var request = new GetSubmodelRefRequest(aasIdentifier, limit, cursor);
        var response = await aasRepositoryHandler.GetSubmodelRefByIdAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}")]
    [OpenApiOperation("GetSubmodelById_AasRepository", "Returns the Submodel", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(Submodel), (int)HttpStatusCode.OK, Description = "Requested Submodel")]
    public async Task<ActionResult<JsonObject>> GetSubmodelByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromQuery] Level level = Level.deep,
        [FromQuery] Extent extent = Extent.withoutBlobValue,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get Submodel through superpath for AAS");
        var request = new GetSubmodelByAasRequest(aasIdentifier, submodelIdentifier, level, extent);
        var response = await aasRepositoryHandler.GetSubmodelByAasIdAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(Jsonization.Serialize.ToJsonObject(response));
    }

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/submodel-elements")]
    [OpenApiOperation("GetAllSubmodelElements_AasRepository", "Returns all submodel elements including their hierarchy", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(SubmodelElementsDto), StatusCodes.Status200OK, Description = "List of found submodel elements")]
    public async Task<ActionResult<SubmodelElementsDto>> GetAllSubmodelElementsByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] Level level = Level.deep,
        [FromQuery] Extent extent = Extent.withoutBlobValue,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get All Submodel Elements through superpath for AAS");
        var request = new GetAllSubmodelElementsByAasRequest(aasIdentifier, submodelIdentifier, limit, cursor, level, extent);
        var response = await aasRepositoryHandler.GetAllSubmodelElementsByAasIdAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/submodel-elements/{idShortPath}")]
    [OpenApiOperation("GetSubmodelElementByPath_AasRepository", "Returns a specific submodel element from the Submodel at a specified path", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(ISubmodelElement), StatusCodes.Status200OK, Description = "Requested submodel element")]
    public async Task<ActionResult<JsonObject>> GetSubmodelElementByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromRoute] string idShortPath,
        [FromQuery] Level level = Level.deep,
        [FromQuery] Extent extent = Extent.withoutBlobValue,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get Submodel Element through superpath for AAS");
        var request = new GetSubmodelElementByAasRequest(aasIdentifier, submodelIdentifier, idShortPath, level, extent);
        var response = await aasRepositoryHandler.GetSubmodelElementByAasIdAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(Jsonization.Serialize.ToJsonObject(response));
    }

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/submodel-elements/{idShortPath}/attachment")]
    [OpenApiOperation("GetFileByPath_AasRepository", "Downloads file content from a specific submodel element from the Submodel at a specified path", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(FileResult), StatusCodes.Status200OK, Description = "Requested file")]
    public async Task<IActionResult> GetFileByPathByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromRoute] string idShortPath,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Get File through superpath for AAS");
        var request = new GetFileByPathByAasIdRequest(aasIdentifier, submodelIdentifier, idShortPath);
        var attachment = await aasRepositoryHandler.GetFileByPathByAasIdAsync(request, cancellationToken).ConfigureAwait(false);
        return new FileContentStreamResult(attachment, ContentDispositionType.attachment);
    }

    [HttpGet("$reference")]
    [OpenApiOperation("GetAllAssetAdministrationShells-Reference", "Returns References to all Asset Administration Shells", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), (int)HttpStatusCode.OK, Description = "Requested Asset Administration Shells as a list of References")]
    public async Task<ActionResult<PagedContentDto>> GetShellsReferenceAsync(
        [FromQuery] string[]? assetIds = null,
        [FromQuery] string? idShort = null,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Start request to get shell references (assetIds/idShort filters)");
        var request = new GetShellsByAssetIdsRequest(assetIds, idShort, limit, cursor);
        var response = await aasRepositoryHandler.GetShellReferencesAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    [HttpGet("{aasIdentifier}/$reference")]
    [OpenApiOperation("GetAssetAdministrationShellById-Reference_AasRepository", "Returns a specific Asset Administration Shell as a Reference", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(Reference), (int)HttpStatusCode.OK, Description = "Requested Asset Administration Shell")]
    public async Task<ActionResult<JsonNode>> GetShellReferenceByIdAsync([FromRoute] string aasIdentifier, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Start request to get shell reference");
        var request = new GetShellRequest(aasIdentifier);
        var response = await aasRepositoryHandler.GetShellReferenceByIdAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/$metadata")]
    [OpenApiOperation("GetSubmodelById-Metadata_AasRepository", "Returns the Submodel's metadata elements", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(Submodel), (int)HttpStatusCode.OK, Description = "Requested Submodel")]
    public Task<ActionResult<JsonNode>> GetSubmodelMetadataByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromQuery] [Description("Not supported for the Metadata content modifier; a request that contains it is rejected (DataEngine extension, not part of the IDTA operation).")] Level? level = null,
        [FromQuery] [Description("Only withoutBlobValue is supported for the Metadata content modifier (DataEngine extension, not part of the IDTA operation).")] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelContentByAasIdAsync(new GetSubmodelByAasRequest(aasIdentifier, submodelIdentifier, level, extent), ContentModifier.Metadata, cancellationToken);

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/$value")]
    [OpenApiOperation("GetSubmodelById-ValueOnly_AasRepository", "Returns the Submodel's ValueOnly representation", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(object), (int)HttpStatusCode.OK, Description = "Requested Submodel")]
    public Task<ActionResult<JsonNode>> GetSubmodelValueOnlyByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        [FromQuery] [DefaultValue(Extent.withoutBlobValue)] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelContentByAasIdAsync(new GetSubmodelByAasRequest(aasIdentifier, submodelIdentifier, level, extent), ContentModifier.Value, cancellationToken);

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/$reference")]
    [OpenApiOperation("GetSubmodelById-Reference_AasRepository", "Returns the Submodel as a Reference", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(Reference), (int)HttpStatusCode.OK, Description = "Requested Submodel as a Reference")]
    public Task<ActionResult<JsonNode>> GetSubmodelReferenceByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromQuery] [IdtaAllowedValues("core")] [Description("Only core is supported for the Reference content modifier (DataEngine extension, not part of the IDTA operation).")] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelContentByAasIdAsync(new GetSubmodelByAasRequest(aasIdentifier, submodelIdentifier, level, null), ContentModifier.Reference, cancellationToken);

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/$path")]
    [OpenApiOperation("GetSubmodelById-Path_AasRepository", "Returns the elements of the submodel in path notation.", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(string[]), (int)HttpStatusCode.OK, Description = "Requested Submodel in Path notation")]
    public Task<ActionResult<JsonNode>> GetSubmodelPathByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelContentByAasIdAsync(new GetSubmodelByAasRequest(aasIdentifier, submodelIdentifier, level, null), ContentModifier.Path, cancellationToken);

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/submodel-elements/$metadata")]
    [OpenApiOperation("GetAllSubmodelElements-Metadata_AasRepository", "Returns all submodel elements including their hierarchy", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), StatusCodes.Status200OK, Description = "List of found submodel elements")]
    public Task<ActionResult<PagedContentDto>> GetAllSubmodelElementsMetadataByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] [Description("Not supported for the Metadata content modifier; a request that contains it is rejected (DataEngine extension, not part of the IDTA operation).")] Level? level = null,
        [FromQuery] [Description("Only withoutBlobValue is supported for the Metadata content modifier (DataEngine extension, not part of the IDTA operation).")] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetAllSubmodelElementsContentByAasIdAsync(new GetAllSubmodelElementsByAasRequest(aasIdentifier, submodelIdentifier, limit, cursor, level, extent), ContentModifier.Metadata, cancellationToken);

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/submodel-elements/$value")]
    [OpenApiOperation("GetAllSubmodelElements-ValueOnly_AasRepository", "Returns all submodel elements including their hierarchy in the ValueOnly representation", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), StatusCodes.Status200OK, Description = "List of found submodel elements in their ValueOnly representation")]
    public Task<ActionResult<PagedContentDto>> GetAllSubmodelElementsValueOnlyByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        [FromQuery] [Description("Determines to which extent the resource is being serialized (DataEngine extension, not part of the IDTA operation).")] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetAllSubmodelElementsContentByAasIdAsync(new GetAllSubmodelElementsByAasRequest(aasIdentifier, submodelIdentifier, limit, cursor, level, extent), ContentModifier.Value, cancellationToken);

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/submodel-elements/$reference")]
    [OpenApiOperation("GetAllSubmodelElements-Reference_AasRepository", "Returns all submodel elements as a list of References", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), StatusCodes.Status200OK, Description = "List of References of the found submodel elements")]
    public Task<ActionResult<PagedContentDto>> GetAllSubmodelElementsReferenceByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] [IdtaAllowedValues("core")] [DefaultValue(Level.core)] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetAllSubmodelElementsContentByAasIdAsync(new GetAllSubmodelElementsByAasRequest(aasIdentifier, submodelIdentifier, limit, cursor, level, null), ContentModifier.Reference, cancellationToken);

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/submodel-elements/$path")]
    [OpenApiOperation("GetAllSubmodelElements-Path_AasRepository", "Returns all submodel elements including their hierarchy", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(PagedContentDto), StatusCodes.Status200OK, Description = "List of found submodel elements in the Path notation")]
    public Task<ActionResult<PagedContentDto>> GetAllSubmodelElementsPathByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromQuery] [Range(1, PaginationValidationExtensions.MaxRequestedLimit)] int limit = GeneralConfig.DefaultPaginationLimit,
        [FromQuery] string? cursor = null,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        [FromQuery] [DefaultValue(Extent.withoutBlobValue)] [Description("This parameter does not affect the Path representation.")] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetAllSubmodelElementsContentByAasIdAsync(new GetAllSubmodelElementsByAasRequest(aasIdentifier, submodelIdentifier, limit, cursor, level, extent), ContentModifier.Path, cancellationToken);

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/submodel-elements/{idShortPath}/$metadata")]
    [OpenApiOperation("GetSubmodelElementByPath-Metadata_AasRepository", "Returns the metadata attributes if a specific submodel element from the Submodel at a specified path", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(ISubmodelElement), StatusCodes.Status200OK, Description = "Requested submodel element")]
    public Task<IActionResult> GetSubmodelElementMetadataByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromRoute] string idShortPath,
        [FromQuery] [Description("Not supported for the Metadata content modifier; a request that contains it is rejected (DataEngine extension, not part of the IDTA operation).")] Level? level = null,
        [FromQuery] [Description("Only withoutBlobValue is supported for the Metadata content modifier (DataEngine extension, not part of the IDTA operation).")] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelElementContentByAasIdAsync(new GetSubmodelElementByAasRequest(aasIdentifier, submodelIdentifier, idShortPath, level, extent), ContentModifier.Metadata, cancellationToken);

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/submodel-elements/{idShortPath}/$value")]
    [OpenApiOperation("GetSubmodelElementByPath-ValueOnly_AasRepository", "Returns a specific submodel element from the Submodel at a specified path in the ValueOnly representation", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK, Description = "Requested submodel element in its ValueOnly representation")]
    public Task<IActionResult> GetSubmodelElementValueOnlyByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromRoute] string idShortPath,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        [FromQuery] [DefaultValue(Extent.withoutBlobValue)] Extent? extent = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelElementContentByAasIdAsync(new GetSubmodelElementByAasRequest(aasIdentifier, submodelIdentifier, idShortPath, level, extent), ContentModifier.Value, cancellationToken);

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/submodel-elements/{idShortPath}/$reference")]
    [OpenApiOperation("GetSubmodelElementByPath-Reference_AasRepository", "Returns the Reference of a specific submodel element from the Submodel at a specified path", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(Reference), StatusCodes.Status200OK, Description = "Requested submodel element in its ValueOnly representation")]
    public Task<IActionResult> GetSubmodelElementReferenceByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromRoute] string idShortPath,
        [FromQuery] [IdtaAllowedValues("core")] [DefaultValue(Level.core)] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelElementContentByAasIdAsync(new GetSubmodelElementByAasRequest(aasIdentifier, submodelIdentifier, idShortPath, level, null), ContentModifier.Reference, cancellationToken);

    [HttpGet("{aasIdentifier}/submodels/{submodelIdentifier}/submodel-elements/{idShortPath}/$path")]
    [OpenApiOperation("GetSubmodelElementByPath-Path_AasRepository", "Returns a specific submodel element from the Submodel at a specified path in the Path notation", "")]
    [IdtaErrorResponses(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(string[]), StatusCodes.Status200OK, Description = "Requested submodel element in the Path notation")]
    public Task<IActionResult> GetSubmodelElementPathByAasIdAsync(
        [FromRoute] string aasIdentifier,
        [FromRoute] string submodelIdentifier,
        [FromRoute] string idShortPath,
        [FromQuery] [DefaultValue(Level.deep)] Level? level = null,
        CancellationToken cancellationToken = default)
        => GetSubmodelElementContentByAasIdAsync(new GetSubmodelElementByAasRequest(aasIdentifier, submodelIdentifier, idShortPath, level, null), ContentModifier.Path, cancellationToken);

    private async Task<ActionResult<JsonNode>> GetSubmodelContentByAasIdAsync(GetSubmodelByAasRequest request, ContentModifier content, CancellationToken cancellationToken)
    {
        logger.LogInformation("Get Submodel with Content={Content} through superpath for AAS", content);
        var response = await aasRepositoryHandler.GetSubmodelContentByAasIdAsync(request, content, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    private async Task<ActionResult<PagedContentDto>> GetAllSubmodelElementsContentByAasIdAsync(GetAllSubmodelElementsByAasRequest request, ContentModifier content, CancellationToken cancellationToken)
    {
        logger.LogInformation("Get All Submodel Elements with Content={Content} through superpath for AAS", content);
        var response = await aasRepositoryHandler.GetAllSubmodelElementsContentByAasIdAsync(request, content, cancellationToken).ConfigureAwait(false);
        return Ok(response);
    }

    private async Task<IActionResult> GetSubmodelElementContentByAasIdAsync(GetSubmodelElementByAasRequest request, ContentModifier content, CancellationToken cancellationToken)
    {
        logger.LogInformation("Get Submodel Element with Content={Content} through superpath for AAS", content);
        var response = await aasRepositoryHandler.GetSubmodelElementContentByAasIdAsync(request, content, cancellationToken).ConfigureAwait(false);

        // A ValueOnly property without value serializes to JSON null, which Ok() would turn into 204.
        return new JsonResult(response);
    }
}
