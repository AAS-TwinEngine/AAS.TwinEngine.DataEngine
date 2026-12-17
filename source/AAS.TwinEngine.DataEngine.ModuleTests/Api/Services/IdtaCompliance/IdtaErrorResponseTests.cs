using System.Net;
using System.Net.Mime;
using System.Text;
using System.Text.Json.Nodes;

using AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Application;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.AasEnvironment.Providers;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.Plugin;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.Plugin.Providers;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Services.SubmodelRepository;
using AAS.TwinEngine.DataEngine.DomainModel.SubmodelRepository;
using AAS.TwinEngine.DataEngine.ModuleTests.Common;

using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;
using NSubstitute.ClearExtensions;
using NSubstitute.ExceptionExtensions;

namespace AAS.TwinEngine.DataEngine.ModuleTests.Api.Services.IdtaCompliance;

/// <summary>
/// Verifies that every failure is returned as the IDTA-01002 Part 2 <c>Result</c> object, both for exceptions handled by
/// the global exception handler and for request binding/validation failures handled by MVC.
/// </summary>
public class IdtaErrorResponseTests : IClassFixture<IdtaErrorResponseTests.ErrorFixture>
{
    private const string SubmodelId = "https://example.com/ids/sm/1234_5678";
    private static readonly string EncodedSubmodelId = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(SubmodelId));

    private readonly ISubmodelRepositoryService _service;
    private readonly HttpClient _client;

    public IdtaErrorResponseTests(ErrorFixture fixture)
    {
        _client = fixture.Client;
        _service = fixture.Service;
        _service.ClearSubstitute(ClearOptions.All);
    }

    public sealed class ErrorFixture : IDisposable
    {
        private readonly ConfigTestFactory _factory;

        public ErrorFixture()
        {
            Service = Substitute.For<ISubmodelRepositoryService>();
            _factory = new ConfigTestFactory("v2-config", services =>
            {
                _ = services.AddSingleton(Substitute.For<IPluginManifestProvider>());
                _ = services.AddSingleton(Substitute.For<IPluginManifestConflictHandler>());
                _ = services.AddSingleton(Substitute.For<ITemplateProvider>());
                _ = services.AddSingleton(Service);
            });
            Client = _factory.CreateClient();
        }

        public ISubmodelRepositoryService Service { get; }

        public HttpClient Client { get; }

        public void Dispose()
        {
            Client.Dispose();
            _factory.Dispose();
        }
    }

    [Fact]
    public async Task GetSubmodel_WhenSubmodelDoesNotExist_ReturnsNotFoundResult()
    {
        _ = _service.GetSubmodelAsync(SubmodelId, Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
                    .ThrowsAsync(new SubmodelNotFoundException(SubmodelId));

        using var response = await _client.GetAsync(new Uri($"/submodels/{EncodedSubmodelId}", UriKind.Relative));

        var message = await AssertSingleMessageAsync(response, HttpStatusCode.NotFound, "Error");
        Assert.Contains(SubmodelId, message["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSubmodel_WhenUnexpectedErrorOccurs_ReturnsInternalServerErrorResultWithoutInternals()
    {
        _ = _service.GetSubmodelAsync(SubmodelId, Arg.Any<SubmodelQueryOptions?>(), Arg.Any<CancellationToken>())
                    .ThrowsAsync(new InvalidOperationException("connection string secret"));

        using var response = await _client.GetAsync(new Uri($"/submodels/{EncodedSubmodelId}", UriKind.Relative));

        var message = await AssertSingleMessageAsync(response, HttpStatusCode.InternalServerError, "Exception");
        Assert.DoesNotContain("secret", message["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/submodels?limit=abc", "limit")]
    [InlineData("/submodels?limit=0", "limit")]
    [InlineData("/submodels?limit=10001", "limit")]
    [InlineData("/submodels?level=unknown", "level")]
    [InlineData("/shell-descriptors?assetKind=unknown", "assetKind")]
    public async Task Request_WhenParameterIsInvalid_ReturnsBadRequestResultNamingTheParameter(string url, string parameter)
    {
        using var response = await _client.GetAsync(new Uri(url, UriKind.Relative));

        var message = await AssertSingleMessageAsync(response, HttpStatusCode.BadRequest, "Error");
        Assert.StartsWith($"{parameter}:", message["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/shell-descriptors?limit=0")]
    [InlineData("/shell-descriptors?cursor=not!!valid!!cursor")]
    [InlineData("/shell-descriptors/in%20valid")]
    [InlineData("/shells?limit=0")]
    [InlineData("/shells?cursor=not!!valid!!cursor")]
    [InlineData("/submodel-descriptors?limit=0")]
    [InlineData("/submodel-descriptors?cursor=not!!valid!!cursor")]
    [InlineData("/submodels?limit=0")]
    [InlineData("/submodels?cursor=not!!valid!!cursor")]
    public async Task ListAndGetRoutes_WhenInputIsMalformed_ReturnBadRequestResultInsteadOfProblemDetails(string url)
    {
        using var response = await _client.GetAsync(new Uri(url, UriKind.Relative));

        _ = await AssertSingleMessageAsync(response, HttpStatusCode.BadRequest, "Error");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[1]")]
    public async Task SearchShellsByAssetLink_WhenBodyIsMalformed_ReturnsBadRequestResultWithoutInternalTypeNames(string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, MediaTypeNames.Application.Json);

        using var response = await _client.PostAsync(new Uri("/lookup/shellsByAssetLink", UriKind.Relative), content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var messages = JsonNode.Parse(await response.Content.ReadAsStringAsync())!["messages"]!.AsArray();
        Assert.NotEmpty(messages);
        Assert.All(messages, message =>
        {
            Assert.Equal("400", message!["code"]!.GetValue<string>());
            Assert.Equal("Error", message["messageType"]!.GetValue<string>());
            Assert.DoesNotContain("AAS.TwinEngine", message["text"]!.GetValue<string>(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task ContentModifier_WhenLevelIsNotAllowed_ReturnsBadRequestResult()
    {
        using var response = await _client.GetAsync(new Uri($"/submodels/{EncodedSubmodelId}/$metadata?level=core", UriKind.Relative));

        _ = await AssertSingleMessageAsync(response, HttpStatusCode.BadRequest, "Error");
    }

    private static async Task<JsonNode> AssertSingleMessageAsync(HttpResponseMessage response, HttpStatusCode statusCode, string messageType)
    {
        Assert.Equal(statusCode, response.StatusCode);
        Assert.Equal(MediaTypeNames.Application.Json, response.Content.Headers.ContentType?.MediaType);

        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        Assert.Equal(["messages"], body.Select(property => property.Key));

        var message = Assert.Single(body["messages"]!.AsArray())!;
        Assert.Equal(((int)statusCode).ToString(System.Globalization.CultureInfo.InvariantCulture), message["code"]!.GetValue<string>());
        Assert.Equal(messageType, message["messageType"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(message["text"]!.GetValue<string>()));
        Assert.InRange(message["correlationId"]!.GetValue<string>().Length, 1, 128);
        Assert.Matches(@"(Z|\+00:00|-00:00)$", message["timestamp"]!.GetValue<string>());
        return message;
    }
}
