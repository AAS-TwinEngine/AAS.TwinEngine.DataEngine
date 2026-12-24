using System.Text.Json.Nodes;

using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.Plugin.Providers;
using AAS.TwinEngine.DataEngine.ModuleTests.Common;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

namespace AAS.TwinEngine.DataEngine.ModuleTests.Api.Services.IdtaCompliance;

/// <summary>
/// Guards the generated OpenAPI document against drifting away from the IDTA-01002 Part 2 (V3.1.3, SSP-002) contract.
/// </summary>
public class IdtaOpenApiDocumentTests : IClassFixture<IdtaOpenApiDocumentTests.DocumentFixture>
{
    private static readonly string[] ErrorStatusCodes = ["400", "401", "403", "404", "405", "409", "500", "501", "default"];

    private readonly JsonObject _document;

    public IdtaOpenApiDocumentTests(DocumentFixture fixture) => _document = fixture.Document;

    public sealed class DocumentFixture
    {
        public DocumentFixture()
        {
            using var factory = new ConfigTestFactory("v2-config", services => services.AddSingleton(Substitute.For<IPluginManifestProvider>()));
            using var client = factory.CreateClient();
            Document = JsonNode.Parse(client.GetStringAsync(new Uri("/swagger/1.0/swagger.json", UriKind.Relative)).GetAwaiter().GetResult())!.AsObject();
        }

        public JsonObject Document { get; }
    }

    [Fact]
    public void EveryOperation_DocumentsIdtaErrorResponsesWithResultSchema()
    {
        foreach (var (path, operation) in Operations())
        {
            var responses = operation["responses"]!.AsObject();
            Assert.True(responses.ContainsKey("default"), $"{path} has no default response");

            foreach (var (code, response) in responses.Where(r => ErrorStatusCodes.Contains(r.Key)))
            {
                var content = response!["content"]?["application/json"];
                Assert.True(content is not null, $"{path} {code} has no application/json content");
                Assert.Equal("#/components/schemas/Result", content!["schema"]!["$ref"]!.GetValue<string>());
                Assert.NotNull(content["example"]?["messages"]);
                Assert.False(string.IsNullOrWhiteSpace(response["description"]?.GetValue<string>()), $"{path} {code} has no description");
            }
        }
    }

    [Fact]
    public void EveryOperation_HasUniqueOperationIdAndDocumentedParameters()
    {
        var operations = Operations().ToList();

        Assert.Equal(operations.Count, operations.Select(o => o.Operation["operationId"]!.GetValue<string>()).Distinct(StringComparer.Ordinal).Count());
        foreach (var (path, operation) in operations)
        {
            foreach (var parameter in operation["parameters"]?.AsArray() ?? [])
            {
                Assert.False(string.IsNullOrWhiteSpace(parameter!["description"]?.GetValue<string>()), $"{path} {parameter["name"]} has no description");
            }
        }
    }

    [Fact]
    public void ResultSchema_MatchesIdtaMessageContract()
    {
        var schemas = _document["components"]!["schemas"]!;
        var message = schemas["Message"]!["properties"]!;

        Assert.Equal(["messages"], schemas["Result"]!["required"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Equal(["messageType", "text"], schemas["Message"]!["required"]!.AsArray().Select(n => n!.GetValue<string>()).Order());
        Assert.Equal(32, message["code"]!["maxLength"]!.GetValue<int>());
        Assert.Equal(128, message["correlationId"]!["maxLength"]!.GetValue<int>());
        Assert.Equal(["Error", "Exception", "Info", "Undefined", "Warning"], schemas["MessageType"]!["enum"]!.AsArray().Select(n => n!.GetValue<string>()).Order());
    }

    [Fact]
    public void GetAllShellDescriptors_MatchesIdtaOperation()
    {
        var operation = Operation("/shell-descriptors");

        Assert.Equal("GetAllAssetAdministrationShellDescriptors", operation["operationId"]!.GetValue<string>());
        Assert.Equal("Returns all Asset Administration Shell Descriptors", operation["summary"]!.GetValue<string>());
        Assert.Equal(["limit", "cursor", "assetKind", "assetType"], ParameterNames(operation));
        Assert.Equal(["200", "400", "403", "500", "default"], operation["responses"]!.AsObject().Select(r => r.Key));
        Assert.Equal("Requested Asset Administration Shell Descriptors", operation["responses"]!["200"]!["description"]!.GetValue<string>());

        var limit = Parameter(operation, "limit")["schema"]!;
        Assert.Equal(1, limit["minimum"]!.GetValue<double>());
        Assert.Equal(100, limit["default"]!.GetValue<int>());

        var assetType = Parameter(operation, "assetType")["schema"]!;
        Assert.Equal(1, assetType["minLength"]!.GetValue<int>());
        Assert.Equal(2048, assetType["maxLength"]!.GetValue<int>());
    }

    [Fact]
    public void GetSelfDescription_MatchesIdtaOperation()
    {
        var operation = Operation("/description");
        var responses = operation["responses"]!.AsObject();

        Assert.Equal("GetSelfDescription", operation["operationId"]!.GetValue<string>());
        Assert.Equal("Returns the self-describing information of a network resource (ServiceDescription)", operation["summary"]!.GetValue<string>());
        Assert.Equal(["200", "401", "403", "default"], responses.Select(response => response.Key).Order());
        Assert.Equal("Requested Description", responses["200"]!["description"]!.GetValue<string>());
    }

    [Fact]
    public void ServiceDescriptionProfileExample_IsOmitted()
    {
        var schema = _document["components"]!["schemas"]!["ServiceDescriptionDto"]!["properties"]!["profiles"]!;

        Assert.Null(schema["example"]);
    }

    [Theory]
    [InlineData("/submodels/{submodelIdentifier}/$value", "level", "deep")]
    [InlineData("/submodels/{submodelIdentifier}/$value", "extent", "withoutBlobValue")]
    [InlineData("/submodels/$reference", "level", "core")]
    public void ContentModifierParameters_DocumentIdtaDefaults(string path, string name, string expectedDefault)
        => Assert.Equal(expectedDefault, FindDefault(Parameter(Operation(path), name)["schema"]!));

    [Fact]
    public void ReferenceContentModifier_OnlyAllowsCoreLevel()
    {
        var level = Parameter(Operation("/submodels/{submodelIdentifier}/submodel-elements/$reference"), "level")["schema"]!;

        Assert.Equal(["core"], level["enum"]!.AsArray().Select(n => n!.GetValue<string>()));
    }

    [Fact]
    public void SubmodelElementsList_UsesIdtaParameterOrder()
        => Assert.Equal(["submodelIdentifier", "limit", "cursor", "level", "extent"], ParameterNames(Operation("/submodels/{submodelIdentifier}/submodel-elements")));

    private IEnumerable<(string Path, JsonObject Operation)> Operations()
        => _document["paths"]!.AsObject()
                              .SelectMany(path => path.Value!.AsObject()
                                                      .Where(method => method.Key is "get" or "post")
                                                      .Select(method => (path.Key, method.Value!.AsObject())));

    private JsonObject Operation(string path)
        => (_document["paths"]![path]!["get"] ?? _document["paths"]![path]!["post"])!.AsObject();

    private static JsonNode Parameter(JsonObject operation, string name)
        => operation["parameters"]!.AsArray().Single(p => p!["name"]!.GetValue<string>() == name)!;

    private static List<string> ParameterNames(JsonObject operation)
        => [.. operation["parameters"]!.AsArray().Select(p => p!["name"]!.GetValue<string>())];

    // NSwag nests nullable enum schemas in oneOf wrappers; the default sits on the outermost schema that declares it.
    private static string? FindDefault(JsonNode schema)
        => schema["default"]?.GetValue<string>() ?? schema["oneOf"]?.AsArray().Select(s => FindDefault(s!)).FirstOrDefault(d => d is not null);
}
