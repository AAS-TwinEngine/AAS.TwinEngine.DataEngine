using AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Application;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Base;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Infrastructure;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.AasEnvironment.Providers;
using AAS.TwinEngine.DataEngine.ServiceConfiguration.Config;

using AasCore.Aas3_1;

using Microsoft.Extensions.Options;

namespace AAS.TwinEngine.DataEngine.ApplicationLogic.Services.AasRepository;

public class AasRepositoryTemplateService(
    ITemplateProvider templateProvider,
    IShellTemplateMappingProvider shellTemplateMappingProvider,
    IOptions<GeneralConfig> generalConfig,
    ILogger<AasRepositoryTemplateService> logger) : IAasRepositoryTemplateService
{
    private readonly ITemplateProvider _templateProvider = templateProvider ?? throw new InvalidDependencyException(nameof(templateProvider), logger);
    private readonly IShellTemplateMappingProvider _shellTemplateMappingProvider = shellTemplateMappingProvider ?? throw new InvalidDependencyException(nameof(shellTemplateMappingProvider), logger);
    private readonly Uri _customerDomainUrl = generalConfig.Value.CustomerDomainUrl ?? throw new InvalidDependencyException(nameof(generalConfig.Value.CustomerDomainUrl), logger);
    private const string SubmodelUrlSegment = "submodel";

    public async Task<IAssetAdministrationShell> GetShellTemplateAsync(string aasIdentifier, CancellationToken cancellationToken)
    {
        var shellTemplate = await GetTemplateAsync(aasIdentifier, _templateProvider.GetShellTemplateAsync, cancellationToken).ConfigureAwait(false);

        string productId;
        try
        {
            productId = _shellTemplateMappingProvider.GetProductIdFromRule(aasIdentifier);
        }
        catch (ResourceNotFoundException ex)
        {
            logger.LogError(ex, "No product ID found for AAS identifier {AasIdentifier}", aasIdentifier);
            throw new ShellNotFoundException(ex, aasIdentifier);
        }

        foreach (var key in from submodel in shellTemplate?.Submodels
                            let key = submodel.Keys.FirstOrDefault()
                            where key != null
                            select key)
        {
            key.Value = _customerDomainUrl + string.Join('/', SubmodelUrlSegment, productId, key.Value);
        }

        return shellTemplate!;
    }

    public Task<IAssetInformation> GetAssetInformationTemplateAsync(string aasIdentifier, CancellationToken cancellationToken)
        => GetTemplateAsync(aasIdentifier, _templateProvider.GetAssetInformationTemplateAsync, cancellationToken);

    public async Task<List<IReference>> GetSubmodelRefByIdAsync(string aasIdentifier, CancellationToken cancellationToken)
    {
        try
        {
            var submodelRefList = await GetTemplateAsync(aasIdentifier, _templateProvider.GetSubmodelRefByIdAsync, cancellationToken).ConfigureAwait(false);
            var productId = _shellTemplateMappingProvider.GetProductIdFromRule(aasIdentifier);

            foreach (var key in submodelRefList.SelectMany(submodelRef => submodelRef.Keys!))
            {
                key.Value = _customerDomainUrl + string.Join('/', SubmodelUrlSegment, productId, key.Value);
            }

            return submodelRefList!;
        }
        catch (Exception ex) when (ex is ResourceNotFoundException or NotFoundException)
        {
            logger.LogError(ex, "No submodel references found for AAS identifier {AasIdentifier}", aasIdentifier);
            throw new ShellNotFoundException(ex, aasIdentifier);
        }
        catch (Exception ex) when (ex is not (InternalServerException or ServiceUnavailableException or OperationCanceledException))
        {
            throw new InternalDataProcessingException(ex);
        }
    }

    private async Task<T> GetTemplateAsync<T>(
        string aasIdentifier,
        Func<string, CancellationToken, Task<T>> templateFetchFunc,
        CancellationToken cancellationToken)
    {
        try
        {
            var templateId = _shellTemplateMappingProvider.GetTemplateId(aasIdentifier);

            return await templateFetchFunc(templateId!, cancellationToken).ConfigureAwait(false);
        }
        catch (ResourceNotFoundException ex)
        {
            throw new TemplateNotFoundException(ex);
        }
        catch (ResponseParsingException ex)
        {
            throw new InternalDataProcessingException(ex);
        }
        catch (RequestTimeoutException ex)
        {
            throw new RepositoryNotAvailableException(ex);
        }
    }
}
