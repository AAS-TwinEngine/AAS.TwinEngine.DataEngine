using System.Text.Json.Nodes;

using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.AasRepository;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.SubmodelRepository;

using AasCore.Aas3_1;

using Microsoft.Extensions.Logging;

using NSubstitute;

namespace AAS.TwinEngine.DataEngine.UnitTests.ApplicationLogic.Services.SubmodelRepository;

public class SerializationServiceTests
{
    private readonly ISubmodelRepositoryService _submodelRepositoryService;
    private readonly IAasRepositoryService _shellService;
    private readonly IConceptDescriptionService _conceptDescriptionService;
    private readonly SerializationService _sut;

    public SerializationServiceTests()
    {
        _submodelRepositoryService = Substitute.For<ISubmodelRepositoryService>();
        _shellService = Substitute.For<IAasRepositoryService>();
        _conceptDescriptionService = Substitute.For<IConceptDescriptionService>();

        var logger = Substitute.For<ILogger<SerializationService>>();
        _sut = new SerializationService(_submodelRepositoryService, _shellService, _conceptDescriptionService, logger);
    }

    [Fact]
    public async Task GetSerializationStreamAsync_ReturnsStream_WhenValidIdsAndConceptDescriptionIsFalse()
    {
        const string AasId = "aas-id";
        const string SubmodelId = "submodel-id";
        const bool IncludeConceptDescriptions = false;
        var shell = CreateShell("validIdShort");
        var submodel = Substitute.For<ISubmodel>();
        _shellService.GetShellByIdAsync(AasId, Arg.Any<CancellationToken>()).Returns(shell);
        _submodelRepositoryService.GetSubmodelAsync(SubmodelId, null, Arg.Any<CancellationToken>()).Returns(submodel);

        var result = await _sut.GetSerializationStreamAsync([AasId], [SubmodelId], IncludeConceptDescriptions, SerializationFormat.AasxPackage, CancellationToken.None);

        Assert.NotNull(result);
        Assert.IsType<FileStream>(result);
    }

    [Fact]
    public async Task GetSerializationStreamAsync_CallsShellService_ForEachAasId()
    {
        var aasIds = new[] { "aas1", "aas2" };
        var submodelIds = new[] { "sub1" };
        const bool IncludeConceptDescriptions = false;
        foreach (var id in aasIds)
        {
            _shellService.GetShellByIdAsync(id, Arg.Any<CancellationToken>())
                         .Returns(Substitute.For<IAssetAdministrationShell>());
        }

        _submodelRepositoryService.GetSubmodelAsync("sub1", null, Arg.Any<CancellationToken>())
                                  .Returns(Substitute.For<ISubmodel>());

        await _sut.GetSerializationStreamAsync(aasIds, submodelIds, IncludeConceptDescriptions, SerializationFormat.AasxPackage, CancellationToken.None);

        foreach (var id in aasIds)
        {
            await _shellService.Received(1).GetShellByIdAsync(id, Arg.Any<CancellationToken>());
        }
    }

    [Fact]
    public async Task GetSerializationStreamAsync_CallsSubmodelRepo_ForEachSubmodelId()
    {
        var aasIds = new[] { "aas1" };
        var submodelIds = new[] { "sub1", "sub2" };
        const bool IncludeConceptDescriptions = false;

        var shell = CreateShell("valididShort");
        _shellService.GetShellByIdAsync("aas1", Arg.Any<CancellationToken>())
                     .Returns(shell);

        foreach (var id in submodelIds)
        {
            _submodelRepositoryService.GetSubmodelAsync(id, null, Arg.Any<CancellationToken>())
                                      .Returns(Substitute.For<ISubmodel>());
        }

        await _sut.GetSerializationStreamAsync(aasIds, submodelIds, IncludeConceptDescriptions, SerializationFormat.AasxPackage, CancellationToken.None);

        foreach (var id in submodelIds)
        {
            await _submodelRepositoryService.Received(1).GetSubmodelAsync(id, null, Arg.Any<CancellationToken>());
        }
    }

    [Fact]
    public async Task GetSerializationStreamAsync_SkipsMiddleFolder_WhenIdShortHasInvalidChars()
    {
        const string AasId = "aas1";
        const string SubmodelId = "sub1";
        const bool IncludeConceptDescriptions = false;

        var shell = CreateShell("invalid/id:short");
        var submodel = Substitute.For<ISubmodel>();

        _shellService.GetShellByIdAsync(AasId, Arg.Any<CancellationToken>()).Returns(shell);
        _submodelRepositoryService.GetSubmodelAsync(SubmodelId, null, Arg.Any<CancellationToken>()).Returns(submodel);

        var result = await _sut.GetSerializationStreamAsync([AasId], [SubmodelId], IncludeConceptDescriptions, SerializationFormat.AasxPackage, CancellationToken.None);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task GetSerializationStreamAsync_ExtractsSemanticIdsFromNestedSubmodelElements_WhenFlagTrue()
    {
        const string AasId = "aas1";
        const string SubmodelId = "sub1";
        const bool IncludeConceptDescriptions = true;
        var shell = CreateShell("validIdShort");
        _shellService.GetShellByIdAsync(AasId, Arg.Any<CancellationToken>()).Returns(shell);
        var submodel = CreateSubmodelWithNestedElements(
            collectionSemanticIds: ["inner-semantic-1"],
            listSemanticIds: ["inner-semantic-2"]);

        _submodelRepositoryService.GetSubmodelAsync(SubmodelId, null, Arg.Any<CancellationToken>())
                                  .Returns(submodel);
        var cd1 = Substitute.For<IConceptDescription>();
        var cd2 = Substitute.For<IConceptDescription>();
        _conceptDescriptionService.GetConceptDescriptionById("inner-semantic-1", Arg.Any<CancellationToken>()).Returns(cd1);
        _conceptDescriptionService.GetConceptDescriptionById("inner-semantic-2", Arg.Any<CancellationToken>()).Returns(cd2);

        var result = await _sut.GetSerializationStreamAsync([AasId], [SubmodelId], IncludeConceptDescriptions, SerializationFormat.AasxPackage, CancellationToken.None);

        Assert.NotNull(result);
        Assert.IsType<FileStream>(result);
        await _conceptDescriptionService.Received(1).GetConceptDescriptionById("inner-semantic-1", Arg.Any<CancellationToken>());
        await _conceptDescriptionService.Received(1).GetConceptDescriptionById("inner-semantic-2", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetSerializationStreamAsync_ReturnsJsonEnvironment_WhenFormatIsJson()
    {
        const string AasId = "https://example.com/aas/1";
        const string SubmodelId = "https://example.com/submodels/1";

        _shellService.GetShellByIdAsync(AasId, Arg.Any<CancellationToken>()).Returns(CreateDeserializedShell(AasId, "TestShell"));
        _submodelRepositoryService.GetSubmodelAsync(SubmodelId, null, Arg.Any<CancellationToken>()).Returns(CreateDeserializedSubmodel(SubmodelId, "TestSubmodel"));

        await using var result = await _sut.GetSerializationStreamAsync([AasId], [SubmodelId], false, SerializationFormat.Json, CancellationToken.None);

        using var reader = new StreamReader(result);
        var content = await reader.ReadToEndAsync();

        Assert.Contains("assetAdministrationShells", content, StringComparison.Ordinal);
        Assert.Contains("submodels", content, StringComparison.Ordinal);
        Assert.Contains(AasId, content, StringComparison.Ordinal);
        Assert.Contains(SubmodelId, content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SerializationFormat.Json)]
    [InlineData(SerializationFormat.AasxPackage)]
    public async Task GetSerializationStreamAsync_SerializesSubmodels_WhenNoAasIdsAreRequested(SerializationFormat format)
    {
        const string SubmodelId = "https://example.com/submodels/1";
        _submodelRepositoryService.GetSubmodelAsync(SubmodelId, null, Arg.Any<CancellationToken>()).Returns(CreateDeserializedSubmodel(SubmodelId, "TestSubmodel"));

        await using var result = await _sut.GetSerializationStreamAsync([], [SubmodelId], false, format, CancellationToken.None);

        Assert.True(result.Length > 0);
        await _shellService.DidNotReceiveWithAnyArgs().GetShellByIdAsync(default!, default);
    }

    [Fact]
    public async Task GetSerializationStreamAsync_ReturnsXmlEnvironment_WhenFormatIsXml()
    {
        const string AasId = "https://example.com/aas/1";
        const string SubmodelId = "https://example.com/submodels/1";

        _shellService.GetShellByIdAsync(AasId, Arg.Any<CancellationToken>()).Returns(CreateDeserializedShell(AasId, "TestShell"));
        _submodelRepositoryService.GetSubmodelAsync(SubmodelId, null, Arg.Any<CancellationToken>()).Returns(CreateDeserializedSubmodel(SubmodelId, "TestSubmodel"));

        await using var result = await _sut.GetSerializationStreamAsync([AasId], [SubmodelId], false, SerializationFormat.Xml, CancellationToken.None);

        using var reader = new StreamReader(result);
        var content = await reader.ReadToEndAsync();

        Assert.StartsWith("<?xml", content, StringComparison.Ordinal);
        Assert.Contains("environment", content, StringComparison.Ordinal);
        Assert.Contains(AasId, content, StringComparison.Ordinal);
        Assert.Contains(SubmodelId, content, StringComparison.Ordinal);
    }

    private static IAssetAdministrationShell CreateDeserializedShell(string id, string idShort)
    {
        var node = JsonNode.Parse($$"""
                                    {
                                      "modelType": "AssetAdministrationShell",
                                      "id": "{{id}}",
                                      "idShort": "{{idShort}}",
                                      "assetInformation": { "assetKind": "Instance" }
                                    }
                                    """);

        return Jsonization.Deserialize.AssetAdministrationShellFrom(node!);
    }

    private static ISubmodel CreateDeserializedSubmodel(string id, string idShort)
    {
        var node = JsonNode.Parse($$"""
                                    {
                                      "modelType": "Submodel",
                                      "id": "{{id}}",
                                      "idShort": "{{idShort}}"
                                    }
                                    """);

        return Jsonization.Deserialize.SubmodelFrom(node!);
    }

    private static IAssetAdministrationShell CreateShell(string idShort)
    {
        var shell = Substitute.For<IAssetAdministrationShell>();
        shell.IdShort.Returns(idShort);
        return shell;
    }

    private static IKey CreateKey(string value)
    {
        var key = Substitute.For<IKey>();
        key.Value.Returns(value);
        return key;
    }

    private static IReference CreateReference(params string[] semanticIds)
    {
        var keys = semanticIds.Select(CreateKey).Cast<IKey>().ToList();
        var reference = Substitute.For<IReference>();
        reference.Keys.Returns(keys);
        return reference;
    }

    private static ISubmodelElement CreateSubmodelElementWithSemanticId(string semanticId)
    {
        var elementObj = Substitute.For([typeof(ISubmodelElement), typeof(IHasSemantics)], null);
        var element = (ISubmodelElement)elementObj;

        var reference = CreateReference(semanticId);
        element.SemanticId.Returns(reference);

        return element;
    }

    private static ISubmodelElementCollection CreateCollection(params ISubmodelElement[] children)
    {
        var collection = Substitute.For<ISubmodelElementCollection>();
        collection.Value.Returns(children.ToList());
        return collection;
    }

    private static ISubmodelElementList CreateList(params ISubmodelElement[] children)
    {
        var list = Substitute.For<ISubmodelElementList>();
        list.Value.Returns(children.ToList());
        return list;
    }

    private static ISubmodel CreateSubmodelWithNestedElements(IEnumerable<string> collectionSemanticIds, IEnumerable<string> listSemanticIds)
    {
        var innerCollectionElements = collectionSemanticIds.Select(CreateSubmodelElementWithSemanticId).ToArray();
        var innerListElements = listSemanticIds.Select(CreateSubmodelElementWithSemanticId).ToArray();

        var collectionElement = CreateCollection(innerCollectionElements);
        var listElement = CreateList(innerListElements);

        var submodel = Substitute.For<ISubmodel>();
        submodel.SubmodelElements.Returns([collectionElement, listElement]);
        return submodel;
    }

    private ISubmodel CreateSubmodelWithSemanticId(string semanticId)
    {
        var submodel = Substitute.For<ISubmodel>();
        submodel.SemanticId.Returns(CreateReference(semanticId));
        return submodel;
    }
}
