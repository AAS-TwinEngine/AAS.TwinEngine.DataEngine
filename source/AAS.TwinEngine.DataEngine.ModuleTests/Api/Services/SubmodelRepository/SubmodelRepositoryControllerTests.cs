using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

using AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Infrastructure;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.AasEnvironment.Providers;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.Plugin;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.Plugin.Providers;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.Shared.Providers;
using AAS.TwinEngine.DataEngine.DomainModel.Shared;
using AAS.TwinEngine.DataEngine.DomainModel.SubmodelRepository;
using AAS.TwinEngine.DataEngine.Infrastructure.Http.Clients;
using AAS.TwinEngine.DataEngine.ModuleTests.Common;
using AAS.TwinEngine.DataEngine.ServiceConfiguration.Config;

using AasCore.Aas3_1;

using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace AAS.TwinEngine.DataEngine.ModuleTests.Api.Services.SubmodelRepository;

public abstract class SubmodelRepositoryControllerTests : IDisposable
{
    private readonly ConfigTestFactory _factory;
    private readonly ITemplateProvider _mockTemplateProvider;
    private readonly HttpClient _client;
    private readonly ICreateClient _httpClientFactory;
    private readonly IFileContentProvider _fileContentProvider;
    private readonly IPluginManifestConflictHandler _mockPluginManifestConflictHandler;

    protected SubmodelRepositoryControllerTests(string configDir)
    {
        _mockTemplateProvider = Substitute.For<ITemplateProvider>();
        var mockPluginManifestProvider = Substitute.For<IPluginManifestProvider>();
        var mockPluginManifestConflictHandler = Substitute.For<IPluginManifestConflictHandler>();
        _mockPluginManifestConflictHandler = mockPluginManifestConflictHandler;
        _httpClientFactory = Substitute.For<ICreateClient>();
        _fileContentProvider = Substitute.For<IFileContentProvider>();

        _factory = new ConfigTestFactory(configDir, services =>
        {
            _ = services.AddSingleton(_httpClientFactory);
            _ = services.AddSingleton(_mockTemplateProvider);
            _ = services.AddSingleton(mockPluginManifestProvider);
            _ = services.AddSingleton(mockPluginManifestConflictHandler);
            _ = services.AddSingleton(_fileContentProvider);
        });

        _client = _factory.CreateClient();
        _ = mockPluginManifestConflictHandler.Manifests.Returns(TestData.CreatePluginManifests());
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task GetSubmodelAsync_WithValidIdentifier_ReturnsOkAsync()
    {
        // Arrange
        using var messageHandlerPlugin1 = new FakeHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage
        {
            StatusCode = HttpStatusCode.OK,
            Content = new StringContent(TestData.CreatePlugin1ResponseForSubmodel())
        }));

        using var messageHandlerPlugin2 = new FakeHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage
        {
            StatusCode = HttpStatusCode.OK,
            Content = new StringContent(TestData.CreatePlugin2ResponseForSubmodel())
        }));

        using var httpClientPlugin1 = new HttpClient(messageHandlerPlugin1);
        httpClientPlugin1.BaseAddress = new Uri("https://testendpoint1.com");

        using var httpClientPlugin2 = new HttpClient(messageHandlerPlugin2);
        httpClientPlugin2.BaseAddress = new Uri("https://testendpoint2.com");

        const string HttpClientNamePlugin1 = $"{HttpClientNames.PluginDataProviderPrefix}TestPlugin1";
        _ = _httpClientFactory.CreateClient(HttpClientNamePlugin1).Returns(httpClientPlugin1);

        const string HttpClientNamePlugin2 = $"{HttpClientNames.PluginDataProviderPrefix}TestPlugin2";
        _ = _httpClientFactory.CreateClient(HttpClientNamePlugin2).Returns(httpClientPlugin2);

        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        var mockSubmodel = TestData.CreateSubmodel();

        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>()).Returns(mockSubmodel);

        // Act
        var response = await _client.GetAsync($"/submodels/{SubmodelId}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.NotNull(json);
        var expectedSubmodel = JsonNode.Parse(TestData.CreateSubmodelWithValues());
        Assert.NotNull(expectedSubmodel);
        Assert.True(JsonNode.DeepEquals(json, expectedSubmodel));
    }

    [Fact]
    public async Task GetSubmodelAsync_WhenTemplateValueIsComplete_DoesNotCallPluginAsync()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        const string TemplateValue = "Template contact";
        var submodel = CreateSubmodelWithElements(TestData.CreateContactName());
        ((Property)submodel.SubmodelElements![0]).Value = TemplateValue;
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
            .Returns(submodel);

        var response = await _client.GetAsync(new Uri($"/submodels/{SubmodelId}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(TemplateValue, json?["submodelElements"]?[0]?["value"]?.GetValue<string>());
        _ = _httpClientFactory.DidNotReceive().CreateClient(Arg.Any<string>());
    }

    [Fact]
    public async Task GetSubmodelAsync_WithTemplateAndPluginValues_RequestsOnlyMissingSemanticIdsAsync()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        const string TemplateEmail = "template@example.com";
        string? pluginRequestBody = null;
        using var messageHandler = new FakeHttpMessageHandler(async (request, cancellationToken) =>
        {
            pluginRequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.OK,
                Content = new StringContent(TestData.CreatePluginResponseForSubmodelElement())
            };
        });

        using var httpClient = new HttpClient(messageHandler)
        {
            BaseAddress = new Uri("https://testendpoint.com")
        };
        const string HttpClientName = $"{HttpClientNames.PluginDataProviderPrefix}TestPlugin1";
        _ = _httpClientFactory.CreateClient(HttpClientName).Returns(httpClient);

        var email = TestData.CreateEmail();
        email.Value = TemplateEmail;
        var submodel = CreateSubmodelWithElements(TestData.CreateContactName(), email);
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
            .Returns(submodel);

        var response = await _client.GetAsync(new Uri($"/submodels/{SubmodelId}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(pluginRequestBody);
        Assert.Contains("http://example.com/idta/digital-nameplate/contact-name", pluginRequestBody, StringComparison.Ordinal);
        Assert.DoesNotContain("http://example.com/idta/digital-nameplate/email", pluginRequestBody, StringComparison.Ordinal);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.NotNull(json);
        var elements = json["submodelElements"]!.AsArray();
        var contactName = elements.Single(element => element?["idShort"]?.GetValue<string>() == "ContactName");
        var emailAddress = elements.Single(element => element?["idShort"]?.GetValue<string>() == "Email");
        Assert.Equal("John Doe", contactName?["value"]?.GetValue<string>());
        Assert.Equal(TemplateEmail, emailAddress?["value"]?.GetValue<string>());
        _ = _httpClientFactory.Received(1).CreateClient(HttpClientName);
    }

    [Fact]
    public async Task GetSubmodelAsync_WithRepeatedListMissingMandatoryValue_Returns500WithoutPluginCallAsync()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        var submodel = CreateSubmodelWithInvalidRepeatedMarkings();
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
            .Returns(submodel);

        var response = await _client.GetAsync(new Uri($"/submodels/{SubmodelId}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        _ = _httpClientFactory.DidNotReceive().CreateClient(Arg.Any<string>());
    }

    [Fact]
    public async Task GetSubmodelAsync_WithNotFound_Returns404Async()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";

        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>()).Throws(new ResourceNotFoundException());

        var response = await _client.GetAsync($"/submodels/{SubmodelId}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetSubmodelAsync_WithInternalServerError_Returns500Async()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";

        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), null, Arg.Any<CancellationToken>()).Throws(new ResponseParsingException());

        var response = await _client.GetAsync($"/submodels/{SubmodelId}");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task GetSubmodelAsync_WhenIdentifierIsInValid_Returns400Async()
    {
        const string SubmodelId = "in valid";

        var response = await _client.GetAsync($"/submodels/{SubmodelId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetSubmodelElementAsync_ReturnsOkAsync()
    {
        // Arrange
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        const string IdShortPath = "ContactName";
        var mockSubmodel = TestData.CreateSubmodel();
        _ = TestData.CreatePluginResponseForSubmodelElement();

        using var messageHandler = new FakeHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage
        {
            StatusCode = HttpStatusCode.OK,
            Content = new StringContent(TestData.CreatePluginResponseForSubmodelElement())
        }));

        using var httpClient = new HttpClient(messageHandler);
        httpClient.BaseAddress = new Uri("https://testendpoint.com");

        const string HttpClientName = $"{HttpClientNames.PluginDataProviderPrefix}TestPlugin1";
        _ = _httpClientFactory.CreateClient(HttpClientName).Returns(httpClient);

        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>()).Returns(mockSubmodel);

        // Act
        var response = await _client.GetAsync(CreateSubmodelElementPath(SubmodelId, IdShortPath));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.NotNull(json);
        var submodelElementResponse = json.ToString();
        var expectedSubmodelElement = TestData.CreateSubmodelElementWithValues();
        Assert.Equal(submodelElementResponse, expectedSubmodelElement);
    }

    [Fact]
    public async Task GetSubmodelElementAsync_ReturnsIndexedProperty_WhenPluginExpandsCollectionListAsync()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        const string IdShortPath = "Markings[1].ContactName";

        using var messageHandler = new FakeHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage
        {
            StatusCode = HttpStatusCode.OK,
            Content = new StringContent(TestData.CreatePluginResponseWithMultipleMarkings())
        }));

        using var httpClient = new HttpClient(messageHandler)
        {
            BaseAddress = new Uri("https://testendpoint.com")
        };
        const string HttpClientName = $"{HttpClientNames.PluginDataProviderPrefix}TestPlugin1";
        _ = _httpClientFactory.CreateClient(HttpClientName).Returns(httpClient);
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
            .Returns(TestData.CreateSubmodelWithPluginExpandedMarkings());

        var response = await _client.GetAsync(CreateSubmodelElementPath(SubmodelId, IdShortPath));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.NotNull(json);
        Assert.Equal("ContactName", json["idShort"]?.GetValue<string>());
        Assert.Equal("Second marking", json["value"]?.GetValue<string>());
        _ = _httpClientFactory.Received(1).CreateClient(HttpClientName);
    }

    [Fact]
    public async Task GetSubmodelElementAsync_ReturnsIndexedProperty_WhenTemplateDefinesMultipleCollectionValuesAsync()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        const string IdShortPath = "Markings[1].ContactName";
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
            .Returns(TestData.CreateSubmodelWithTemplateDefinedMarkings());

        var response = await _client.GetAsync(CreateSubmodelElementPath(SubmodelId, IdShortPath));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.NotNull(json);
        Assert.Equal("ContactName", json["idShort"]?.GetValue<string>());
        Assert.Equal("Second template marking", json["value"]?.GetValue<string>());
        _ = _httpClientFactory.DidNotReceive().CreateClient(Arg.Any<string>());
    }

    [Fact]
    public async Task GetSubmodelElementAsync_WithNotFound_Returns404Async()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";

        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>()).Throws(new ResourceNotFoundException());

        var response = await _client.GetAsync(CreateSubmodelElementPath(SubmodelId, "Test"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetFileAttachmentAsync_WhenElementIsFileWithHttpUrl_StreamsContentAsync()
    {
        // Arrange
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        const string IdShortPath = "Thumbnail";
        const string FileUrl = "https://example.com/logo.png";
        var fileBytes = Encoding.UTF8.GetBytes("fake-image-bytes");

        using var messageHandler = new FakeHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage
        {
            StatusCode = HttpStatusCode.OK,
            Content = new StringContent(TestData.CreatePluginResponseForFileAttachment())
        }));

        using var httpClient = new HttpClient(messageHandler);
        httpClient.BaseAddress = new Uri("https://testendpoint.com");

        const string HttpClientName = $"{HttpClientNames.PluginDataProviderPrefix}TestPlugin1";
        _ = _httpClientFactory.CreateClient(HttpClientName).Returns(httpClient);

        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>()).Returns(TestData.CreateSubmodel());

        var fileContentResponse = new FileContentResponse(new MemoryStream(fileBytes));
        _ = _fileContentProvider.GetFileContentAsync(FileUrl, Arg.Any<CancellationToken>()).Returns(fileContentResponse);

        // Act
        var response = await _client.GetAsync($"/submodels/{SubmodelId}/submodel-elements/{IdShortPath}/attachment");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(fileBytes, body);
        Assert.Contains("logo.png", response.Content.Headers.ContentDisposition?.ToString(), StringComparison.Ordinal);
        await _fileContentProvider.Received(1).GetFileContentAsync(FileUrl, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetFileAttachmentAsync_WhenElementIsNotFile_Returns400Async()
    {
        // Arrange
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        const string IdShortPath = "ContactName";

        using var messageHandler = new FakeHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage
        {
            StatusCode = HttpStatusCode.OK,
            Content = new StringContent(TestData.CreatePluginResponseForSubmodelElement())
        }));

        using var httpClient = new HttpClient(messageHandler);
        httpClient.BaseAddress = new Uri("https://testendpoint.com");

        const string HttpClientName = $"{HttpClientNames.PluginDataProviderPrefix}TestPlugin1";
        _ = _httpClientFactory.CreateClient(HttpClientName).Returns(httpClient);

        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>()).Returns(TestData.CreateSubmodel());

        // Act
        var response = await _client.GetAsync($"/submodels/{SubmodelId}/submodel-elements/{IdShortPath}/attachment");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetSubmodelElementAsync_WhenIdentifierIsInValid_Returns400Async()
    {
        const string SubmodelId = "in valid";

        var response = await _client.GetAsync(CreateSubmodelElementPath(SubmodelId, "Test"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetSubmodelElementAsync__WithInternalServerError_Returns500Async()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";

        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), null, Arg.Any<CancellationToken>()).Throws(new ResponseParsingException());

        var response = await _client.GetAsync(CreateSubmodelElementPath(SubmodelId, "Test"));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Theory]
    [InlineData("../../../etc/passwd")]
    [InlineData(@"..\..\windows\system32")]
    [InlineData("element/../otherElement")]
    [InlineData("%2e%2e/config")]
    public async Task GetSubmodelElement_PathTraversalInIdShortPath_Returns400BadRequestAsync(string maliciousIdShortPath)
    {
        var validSubmodelId = EncodeBase64Url("https://example.com/submodels/test");

        var response = await _client.GetAsync(CreateSubmodelElementPath(validSubmodelId, maliciousIdShortPath));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("<script>alert('xss')</script>")]
    [InlineData("<img onerror=alert('xss')>")]
    [InlineData("element<script>alert(1)</script>")]
    [InlineData("<svg/onload=alert('xss')>")]
    public async Task GetSubmodelElement_XssInIdShortPath_Returns400BadRequestAsync(string maliciousIdShortPath)
    {
        var validSubmodelId = EncodeBase64Url("https://example.com/submodels/test");

        var response = await _client.GetAsync(CreateSubmodelElementPath(validSubmodelId, maliciousIdShortPath));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("' OR '1'='1")]
    [InlineData("element'; DROP TABLE--")]
    [InlineData("1 UNION SELECT *")]
    [InlineData("admin'--")]
    public async Task GetSubmodelElement_SqlInjectionInIdShortPath_Returns400BadRequestAsync(string maliciousIdShortPath)
    {
        var validSubmodelId = EncodeBase64Url("https://example.com/submodels/test");

        var response = await _client.GetAsync(CreateSubmodelElementPath(validSubmodelId, maliciousIdShortPath));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("javascript:alert('xss')")]
    [InlineData("data:text/html,<script>")]
    [InlineData("file:///etc/passwd")]
    [InlineData("vbscript:msgbox('xss')")]
    public async Task GetSubmodelElement_DangerousProtocolInIdShortPath_Returns400BadRequestAsync(string maliciousIdShortPath)
    {
        var validSubmodelId = EncodeBase64Url("https://example.com/submodels/test");

        var response = await _client.GetAsync(CreateSubmodelElementPath(validSubmodelId, maliciousIdShortPath));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("element with spaces")]
    [InlineData("element/slash")]
    [InlineData("element\\backslash")]
    [InlineData("element|pipe")]
    [InlineData("element;semicolon")]
    public async Task GetSubmodelElement_InvalidCharactersInIdShortPath_Returns400BadRequestAsync(string invalidIdShortPath)
    {
        var validSubmodelId = EncodeBase64Url("https://example.com/submodels/test");

        var response = await _client.GetAsync(CreateSubmodelElementPath(validSubmodelId, invalidIdShortPath));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("ContactInformation1")]
    [InlineData("ManufacturerName")]
    [InlineData("element.subelement.property")]
    [InlineData("list[0]")]
    [InlineData("element[3].property")]
    [InlineData("collection_item-name")]
    public async Task GetSubmodelElement_ValidIdShortPath_DoesNotReturn400Async(string validIdShortPath)
    {
        var validSubmodelId = EncodeBase64Url("https://example.com/submodels/test");
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), null, Arg.Any<CancellationToken>())
        .Throws(new ResourceNotFoundException());

        var response = await _client.GetAsync(CreateSubmodelElementPath(validSubmodelId, validIdShortPath));

        Assert.NotEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("not!!valid")]
    [InlineData("invalid base64")]
    public async Task GetSubmodel_InvalidBase64_Returns400BadRequestAsync(string invalidBase64)
    {
        var response = await _client.GetAsync($"/submodels/{invalidBase64}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static Submodel CreateSubmodelWithElements(params ISubmodelElement[] elements)
    {
        var submodel = TestData.CreateSubmodel();
        submodel.SubmodelElements = [.. elements];
        return submodel;
    }

    private static Submodel CreateSubmodelWithInvalidRepeatedMarkings()
    {
        static SubmodelElementCollection CreateMarking(string idShort, string name, string color, string code)
        {
            static Property CreateProperty(string idShort, string semanticId, string value) => new(
                idShort: idShort,
                valueType: DataTypeDefXsd.String,
                value: value,
                semanticId: new Reference(ReferenceTypes.ExternalReference, [new Key(KeyTypes.Property, semanticId)]),
                qualifiers: [new Qualifier(type: "Cardinality", valueType: DataTypeDefXsd.String, value: "One")]);

            return new SubmodelElementCollection(
                idShort: idShort,
                semanticId: new Reference(ReferenceTypes.ExternalReference, [new Key(KeyTypes.SubmodelElementCollection, "http://test/marking")]),
                qualifiers: [new Qualifier(type: "Cardinality", valueType: DataTypeDefXsd.String, value: "ZeroToMany")],
                value:
                [
                    CreateProperty("Name", "http://test/marking/name", name),
                    CreateProperty("Color", "http://test/marking/color", color),
                    CreateProperty("Code", "http://test/marking/code", code)
                ]);
        }

        var makings = new SubmodelElementList(
            typeValueListElement: AasSubmodelElements.SubmodelElementCollection,
            idShort: "Makings",
            semanticId: new Reference(ReferenceTypes.ExternalReference, [new Key(KeyTypes.SubmodelElementList, "http://test/makings")]),
            qualifiers: [new Qualifier(type: "Cardinality", valueType: DataTypeDefXsd.String, value: "One")],
            value:
            [
                CreateMarking("Marking0", "Stamp 1", "Blue", "A"),
                CreateMarking("Marking1", "Stamp 2", "", "B")
            ]);

        return CreateSubmodelWithElements(makings);
    }

    [Theory]
    [InlineData("<svg/onload=alert('xss')>")]
    [InlineData("1 UNION SELECT * FROM submodels")]
    [InlineData("javascript:alert(1)")]
    public async Task GetSubmodel_MaliciousPattern_Returns400BadRequestAsync(string maliciousContent)
    {
        var encoded = EncodeBase64Url(maliciousContent);

        var response = await _client.GetAsync($"/submodels/{encoded}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static string EncodeBase64Url(string plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
        {
            return string.Empty;
        }

        var bytes = Encoding.UTF8.GetBytes(plainText);
        return WebEncoders.Base64UrlEncode(bytes);
    }

    [Fact]
    public async Task GetSubmodelElementReferenceAsync_WithListIndexPath_ReturnsModelReferenceAsync()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
            .Returns(TestData.CreateSubmodelWithTemplateDefinedMarkings());
        var expected = JsonNode.Parse("""
            {
              "type": "ModelReference",
              "keys": [
                { "type": "Submodel", "value": "ContactInformation" },
                { "type": "SubmodelElementList", "value": "Markings" },
                { "type": "SubmodelElementCollection", "value": "1" },
                { "type": "Property", "value": "ContactName" }
              ]
            }
            """);

        var response = await _client.GetAsync($"{CreateSubmodelElementPath(SubmodelId, "Markings[1].ContactName")}/$reference");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonNode>();
        Assert.True(JsonNode.DeepEquals(expected, json), json?.ToJsonString());
    }

    [Fact]
    public async Task GetSubmodelValueOnlyAsync_ReturnsUnnamedValueObjectAsync()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
            .Returns(TestData.CreateSubmodelWithTemplateDefinedMarkings());
        var expected = JsonNode.Parse("""
            { "Markings": [ { "ContactName": "First template marking" }, { "ContactName": "Second template marking" } ] }
            """);

        var response = await _client.GetAsync($"/submodels/{SubmodelId}/$value");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonNode>();
        Assert.True(JsonNode.DeepEquals(expected, json), json?.ToJsonString());
    }

    [Fact]
    public async Task GetSubmodelPathAsync_ReturnsIdShortPathsAsync()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
            .Returns(TestData.CreateSubmodelWithTemplateDefinedMarkings());

        var response = await _client.GetAsync($"/submodels/{SubmodelId}/$path");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<string[]>();
        Assert.Equal(["Markings", "Markings[0]", "Markings[0].ContactName", "Markings[1]", "Markings[1].ContactName"], json);
    }

    [Fact]
    public async Task GetSubmodelMetadataAsync_ReturnsSubmodelWithoutElementsAsync()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
            .Returns(TestData.CreateSubmodelWithTemplateDefinedMarkings());

        var response = await _client.GetAsync($"/submodels/{SubmodelId}/$metadata");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.NotNull(json);
        Assert.Equal("ContactInformation", json["id"]?.GetValue<string>());
        Assert.False(json.ContainsKey("submodelElements"));
    }

    [Theory]
    [InlineData("$metadata?level=deep")]
    [InlineData("$metadata?extent=withBlobValue")]
    [InlineData("$reference?level=deep")]
    [InlineData("submodel-elements/Markings%5B0%5D.ContactName/$path")]
    public async Task GetSubmodelContentAsync_WithUnsupportedModifierCombination_Returns400Async(string relativePath)
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
            .Returns(TestData.CreateSubmodelWithTemplateDefinedMarkings());

        var response = await _client.GetAsync($"/submodels/{SubmodelId}/{relativePath}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // Annotated relationships have no value-filling handler, so they are placed in a template-owned list (more than one item),
    // which the pipeline serves directly from the template.
    [Fact]
    public async Task GetSubmodelElementReferenceAsync_WithAnnotationPath_ReturnsModelReferenceAsync()
    {
        const string SubmodelId = "Q29udGFjdEluZm9ybWF0aW9u";
        var relationships = new SubmodelElementList(
            typeValueListElement: AasSubmodelElements.AnnotatedRelationshipElement,
            idShort: "Relations",
            semanticId: new Reference(ReferenceTypes.ExternalReference, [new Key(KeyTypes.GlobalReference, "http://example.com/idta/relations")]),
            qualifiers: [new Qualifier(type: "Cardinality", valueType: DataTypeDefXsd.String, value: "One")],
            value: [CreateAnnotatedRelationship("First note"), CreateAnnotatedRelationship("Second note")]);
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
            .Returns(CreateSubmodelWithElements(relationships));
        var expected = JsonNode.Parse("""
            {
              "type": "ModelReference",
              "keys": [
                { "type": "Submodel", "value": "ContactInformation" },
                { "type": "SubmodelElementList", "value": "Relations" },
                { "type": "AnnotatedRelationshipElement", "value": "1" },
                { "type": "Property", "value": "Note" }
              ]
            }
            """);

        var response = await _client.GetAsync($"{CreateSubmodelElementPath(SubmodelId, "Relations[1].Note")}/$reference");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonNode>();
        Assert.True(JsonNode.DeepEquals(expected, json), json?.ToJsonString());
    }

    private static AnnotatedRelationshipElement CreateAnnotatedRelationship(string note)
    {
        var reference = new Reference(ReferenceTypes.ExternalReference, [new Key(KeyTypes.GlobalReference, "urn:example:related")]);
        return new AnnotatedRelationshipElement(
            first: reference,
            second: reference,
            semanticId: new Reference(ReferenceTypes.ExternalReference, [new Key(KeyTypes.GlobalReference, "http://example.com/idta/relations/relation")]),
            qualifiers: [new Qualifier(type: "Cardinality", valueType: DataTypeDefXsd.String, value: "One")],
            annotations:
            [
                new Property(DataTypeDefXsd.String, idShort: "Note", value: note),
                new Property(DataTypeDefXsd.String, idShort: "Other", value: "other")
            ]);
    }

    private static string CreateSubmodelElementPath(string submodelIdentifier, string idShortPath)
        => $"/submodels/{submodelIdentifier}/submodel-elements/{Uri.EscapeDataString(idShortPath)}";

    #region GetAllSubmodels filters (IDTA SSP-002)

    [Fact]
    public async Task GetAllSubmodelsAsync_WithShellIdShort_ReturnsOnlySubmodelsOfMatchingShellAsync()
    {
        ArrangeSubmodelListing();

        var response = await _client.GetAsync("/submodels?idShort=Product1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = (await response.Content.ReadFromJsonAsync<JsonObject>())!["result"]!.AsArray();
        Assert.Equal(
            ["https://mm-software.com/submodel/000-001/Nameplate", "https://mm-software.com/submodel/000-001/ContactInformation"],
            result.Select(submodel => submodel!["id"]!.GetValue<string>()));
    }

    [Fact]
    public async Task GetAllSubmodelsAsync_WithUnknownIdShort_ReturnsOkWithEmptyResultAsync()
    {
        ArrangeSubmodelListing();

        var response = await _client.GetAsync("/submodels?idShort=UnknownProduct");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await response.Content.ReadFromJsonAsync<JsonObject>())!["result"]!.AsArray());
    }

    [Theory]
    [InlineData("urn:nomatch")]
    [InlineData("dXJuOm5vbWF0Y2g")]
    public async Task GetAllSubmodelsAsync_WithSemanticIdMatchingNoTemplate_ReturnsOkWithEmptyResultAsync(string semanticId)
    {
        ArrangeSubmodelListing();
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateBySemanticIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((ISubmodel?)null);

        var response = await _client.GetAsync($"/submodels?semanticId={Uri.EscapeDataString(semanticId)}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await response.Content.ReadFromJsonAsync<JsonObject>())!["result"]!.AsArray());
    }

    [Fact]
    public async Task GetAllSubmodelsAsync_WithSemanticIdUnknownToTemplateRepository_ReturnsOkWithEmptyResultAsync()
    {
        ArrangeSubmodelListing();
        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateBySemanticIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).ThrowsAsync(new ResourceNotFoundException());

        var response = await _client.GetAsync("/submodels?semanticId=dXJuOm5vbWF0Y2g");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await response.Content.ReadFromJsonAsync<JsonObject>())!["result"]!.AsArray());
    }

    /// <summary>
    /// Two shells (Product1/000-001, Product2/000-002), each referencing a Nameplate and a ContactInformation submodel, served by a
    /// single plugin that filters shells by the aastwinengine-idshort header like the real plugins do.
    /// </summary>
    private void ArrangeSubmodelListing()
    {
        var manifest = TestData.CreatePluginManifests()[0];
        manifest.Capabilities.HasAssetIdSearch = true;
        _ = _mockPluginManifestConflictHandler.Manifests.Returns([manifest]);

        (string IdShort, string Id)[] shells = [("Product1", "https://mm-software.com/ids/aas/000-001"), ("Product2", "https://mm-software.com/ids/aas/000-002")];

        static string ShellsResponse(IEnumerable<(string IdShort, string Id)> shells) => new JsonObject
        {
            ["paging_metadata"] = new JsonObject { ["cursor"] = null },
            ["result"] = new JsonArray([.. shells.Select(shell => (JsonNode)new JsonObject { ["idShort"] = shell.IdShort, ["id"] = shell.Id })])
        }.ToJsonString();

        _ = _httpClientFactory.CreateClient($"{HttpClientNames.PluginDataProviderPrefix}TestPlugin1")
            .Returns(_ => new HttpClient(new FakeHttpMessageHandler((request, _) =>
            {
                if (request.Method != HttpMethod.Get)
                {
                    return Task.FromResult(new HttpResponseMessage { StatusCode = HttpStatusCode.OK, Content = new StringContent(TestData.CreatePlugin1ResponseForSubmodel()) });
                }

                var idShortFilter = request.Headers.TryGetValues("aastwinengine-idshort", out var values) ? values.Single() : null;
                var matchingShells = shells.Where(shell => idShortFilter is null || shell.IdShort == idShortFilter);
                return Task.FromResult(new HttpResponseMessage { StatusCode = HttpStatusCode.OK, Content = new StringContent(ShellsResponse(matchingShells)) });
            }))
            {
                BaseAddress = new Uri("https://testendpoint1.com")
            });

        // The template service rewrites key values in place, so every call needs fresh references.
        _ = _mockTemplateProvider.GetSubmodelRefByIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => [
                new Reference(ReferenceTypes.ModelReference, [new Key(KeyTypes.Submodel, "Nameplate")]),
                new Reference(ReferenceTypes.ModelReference, [new Key(KeyTypes.Submodel, "ContactInformation")])
            ]);

        _ = _mockTemplateProvider.GetFilteredSubmodelTemplateAsync(Arg.Any<string>(), Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
            .Returns(_ => TestData.CreateSubmodel());
    }

    #endregion
}

public class SubmodelRepositoryControllerTestsV1Config() : SubmodelRepositoryControllerTests("v1-config");

public class SubmodelRepositoryControllerTestsV2Config() : SubmodelRepositoryControllerTests("v2-config");

public class FakeHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => send(request, cancellationToken);
}
