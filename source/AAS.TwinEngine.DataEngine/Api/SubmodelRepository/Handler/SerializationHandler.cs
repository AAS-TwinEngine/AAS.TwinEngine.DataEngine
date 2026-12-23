using AAS.TwinEngine.DataEngine.Api.Shared;
using AAS.TwinEngine.DataEngine.Api.SubmodelRepository.Requests;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Application;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Infrastructure;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Extensions;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.SubmodelRepository;

using Microsoft.AspNetCore.Mvc;

namespace AAS.TwinEngine.DataEngine.Api.SubmodelRepository.Handler;

public class SerializationHandler(
    ILogger<SerializationHandler> logger,
    ISerializationService serializationService) : ISerializationHandler
{
    public Task<FileStreamResult> GetSerializationAsync(
        SerializationRequest request,
        CancellationToken cancellationToken)
        => GetSerializationResourceAsync(
                                         request.AasIdentifier,
                                         request.SubmodelIdentifier,
                                         request.IncludeConceptDescriptions,
                                         SerializationFormatResolver.Resolve(request.AcceptHeader),
                                         cancellationToken);

    private async Task<FileStreamResult> GetSerializationResourceAsync(
        IList<string>? encodedAasIds,
        IList<string>? encodedSubmodelIds,
        bool? includeConceptDescriptions,
        SerializationFormat format,
        CancellationToken cancellationToken)
    {
        var hasAasIds = encodedAasIds is { Count: > 0 };
        var hasSubmodelIds = encodedSubmodelIds is { Count: > 0 };
        if (!hasAasIds && !hasSubmodelIds)
        {
            logger.LogError("Serialization requires at least one aasIds or submodelIds value.");
            throw new InvalidUserInputException("At least one of the query parameters 'aasIds' or 'submodelIds' must be provided.");
        }

        var decodedAasIds = DecodeIdentifiers(encodedAasIds);
        var decodedSubmodelIds = DecodeIdentifiers(encodedSubmodelIds);
        var conceptDescriptions = includeConceptDescriptions ?? false;

        logger.LogInformation("Start serializing AAS IDs: {AasIds} and Submodel IDs: {SubmodelIds} as {Format}",
                              decodedAasIds,
                              decodedSubmodelIds,
                              format);

        var stream = await serializationService
                           .GetSerializationStreamAsync(decodedAasIds, decodedSubmodelIds, conceptDescriptions, format, cancellationToken)
                           .ConfigureAwait(false);

        var primaryId = decodedAasIds.Count > 0 ? decodedAasIds[0] : decodedSubmodelIds[0];

        ValidateResourceExists(stream, "Serialization", primaryId);

        var fileName = $"{primaryId}.{SerializationMediaTypes.ToFileExtension(format)}";
        return new FileStreamResult(stream, SerializationMediaTypes.ToMediaType(format))
        {
            FileDownloadName = fileName
        };
    }

    private IList<string> DecodeIdentifiers(IList<string>? encodedIds)
        => encodedIds is null ? [] : [.. encodedIds.Select(encodedId => encodedId.DecodeBase64Url(logger))];

    private void ValidateResourceExists<T>(T? result, string resourceName, string key) where T : class
    {
        if (result == null)
        {
            logger.LogWarning("{ResourceName} not found for key: {Key}", resourceName, key);
            throw new ResourceNotFoundException();
        }
    }
}
