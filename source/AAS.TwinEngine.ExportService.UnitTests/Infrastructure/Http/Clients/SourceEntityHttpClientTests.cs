using System.Diagnostics;
using System.Net;

using AAS.TwinEngine.ExportService.ApplicationLogic.Exceptions;
using AAS.TwinEngine.ExportService.DomainModel;
using AAS.TwinEngine.ExportService.Infrastructure.Http.Clients;
using AAS.TwinEngine.ExportService.ServiceConfiguration.Config;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using NSubstitute;

namespace AAS.TwinEngine.ExportService.UnitTests.Infrastructure.Http.Clients;

public class SourceEntityHttpClientTests
{
    private readonly IHttpClientFactory _httpClientFactory = Substitute.For<IHttpClientFactory>();
    private readonly ILogger<SourceEntityHttpClient> _logger = Substitute.For<ILogger<SourceEntityHttpClient>>();
    private readonly ExportServiceConfig _configValue = new();
    private readonly IOptions<ExportServiceConfig> _config;

    public SourceEntityHttpClientTests()
    {
        _config = Options.Create(_configValue);
        _configValue.Sources.Shells = new EndpointConfig
        {
            Enabled = true,
            BaseUrl = "http://localhost:8080",
            Path = "/api/v3.0/shells"
        };
    }

    private sealed class DelegatingTestHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;
        public List<HttpRequestMessage> Requests { get; } = new();

        public DelegatingTestHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
            => _handler = handler;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(_handler(request));
        }
    }

    private SourceEntityHttpClient CreateSut(HttpMessageHandler handler)
    {
        var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:8080") };
        _httpClientFactory.CreateClient(Arg.Any<string>()).Returns(client);
        return new SourceEntityHttpClient(_httpClientFactory, _config, _logger);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourceRequest_WhenCallerCancels_PropagatesCancellation(bool byId)
    {
        using var cts = new CancellationTokenSource();
        var sut = CreateSut(new DelegatingTestHandler(_ =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        }));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => byId
            ? sut.GetByIdAsync(EntityKind.Shell, "shell-1", cts.Token)
            : sut.ReadAllAsync(EntityKind.Shell, cts.Token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourceRequest_WhenHttpTimesOutWithoutCallerCancellation_IsUnavailable(bool byId)
    {
        var sut = CreateSut(new DelegatingTestHandler(_ => throw new OperationCanceledException()));

        await Assert.ThrowsAsync<SourceUnavailableException>(() => byId
            ? sut.GetByIdAsync(EntityKind.Shell, "shell-1", CancellationToken.None)
            : sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None));
    }

    [Fact]
    public async Task ReadAllAsync_WhenEndpointDisabled_ReturnsEmptyListWithoutHttpCall()
    {
        // Arrange
        _configValue.Sources.Shells.Enabled = false;
        var handler = new DelegatingTestHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var sut = CreateSut(handler);

        // Act
        var result = await sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None);

        // Assert
        Assert.Empty(result);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ReadAllAsync_WhenEndpointPathIsMissing_ThrowsSourceUnavailableException(string? path)
    {
        // Arrange
        _configValue.Sources.Shells.Path = path!;
        var handler = new DelegatingTestHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var sut = CreateSut(handler);

        // Act & Assert
        await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None));
    }

    [Fact]
    public async Task ReadAllAsync_WhenPlainJsonArrayWithId_ParsesEntities()
    {
        // Arrange
        const string json = "[{\"id\":\"shell-1\",\"name\":\"first\"},{\"id\":\"shell-2\",\"name\":\"second\"}]";
        var handler = new DelegatingTestHandler(req => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json)
        });
        var sut = CreateSut(handler);

        // Act
        var result = await sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal("shell-1", result[0].Identifier);
        Assert.Equal("{\"id\":\"shell-1\",\"name\":\"first\"}", result[0].RawJson);
        Assert.Equal("shell-2", result[1].Identifier);
        Assert.Equal("{\"id\":\"shell-2\",\"name\":\"second\"}", result[1].RawJson);
    }

    [Fact]
    public async Task ReadAllAsync_WhenPlainJsonArrayWithIdentificationId_ParsesEntities()
    {
        // Arrange
        const string json = "[{\"identification\":{\"id\":\"urn:shell:legacy\"}}]";
        var handler = new DelegatingTestHandler(req => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json)
        });
        var sut = CreateSut(handler);

        // Act
        var result = await sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None);

        // Assert
        Assert.Single(result);
        Assert.Equal("urn:shell:legacy", result[0].Identifier);
    }

    [Fact]
    public async Task ReadAllAsync_WhenPagedResponse_FollowsCursorUntilExhausted()
    {
        // Arrange
        var handler = new DelegatingTestHandler(req =>
        {
            var uri = req.RequestUri?.ToString() ?? string.Empty;
            if (!uri.Contains("cursor=", StringComparison.Ordinal))
            {
                // Page 1
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"paging_metadata\":{\"cursor\":\"page2_token\"},\"result\":[{\"id\":\"e1\"}]}")
                };
            }
            if (uri.Contains("cursor=page2_token", StringComparison.Ordinal))
            {
                // Page 2 (last)
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"paging_metadata\":{\"cursor\":\"\"},\"result\":[{\"id\":\"e2\"}]}")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        var sut = CreateSut(handler);

        // Act
        var result = await sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal("e1", result[0].Identifier);
        Assert.Equal("e2", result[1].Identifier);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task ReadAllAsync_WhenSourcePageDelayIsConfigured_DelaysBetweenPageRequests()
    {
        _configValue.Performance.SourcePageRequestDelayMilliseconds = 100;
        var handler = new DelegatingTestHandler(req =>
        {
            var uri = req.RequestUri?.ToString() ?? string.Empty;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(uri.Contains("cursor=", StringComparison.Ordinal)
                    ? "{\"result\":[{\"id\":\"e2\"}]}"
                    : "{\"paging_metadata\":{\"cursor\":\"next\"},\"result\":[{\"id\":\"e1\"}]}")
            };
        });
        var sut = CreateSut(handler);
        var stopwatch = Stopwatch.StartNew();

        var result = await sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None);

        stopwatch.Stop();
        Assert.Equal(2, result.Count);
        Assert.Equal(2, handler.Requests.Count);
        Assert.True(stopwatch.ElapsedMilliseconds >= 80, $"Expected at least 80ms elapsed, got {stopwatch.ElapsedMilliseconds}ms.");
    }

    [Fact]
    public async Task ReadAllAsync_WhenLimitIsConfigured_IncludesItOnEveryPageRequest()
    {
        // Arrange
        _configValue.Sources.Shells.Limit = 250;
        var handler = new DelegatingTestHandler(req =>
        {
            var uri = req.RequestUri?.ToString() ?? string.Empty;
            if (!uri.Contains("cursor=", StringComparison.Ordinal))
            {
                Assert.Contains("limit=250", uri);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"paging_metadata\":{\"cursor\":\"c1\"},\"result\":[{\"id\":\"e1\"}]}")
                };
            }

            Assert.Contains("limit=250&cursor=c1", uri);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"paging_metadata\":{\"cursor\":null},\"result\":[]}")
            };
        });
        var sut = CreateSut(handler);

        // Act
        var result = await sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None);

        // Assert
        Assert.Single(result);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Theory]
    [InlineData("/api/v3.0/submodels?extent=withBlobValue&filter=active", true)]
    [InlineData("/api/v3.0/submodels?extent=withoutBlobValue&filter=active", false)]
    [InlineData("/api/v3.0/submodels", false)]
    public async Task ReadAllAsync_WhenReadingSubmodels_UsesConfiguredQueryOnEveryPage(string path, bool includesBlobValue)
    {
        _configValue.Sources.Submodels = new EndpointConfig { Enabled = true, Path = path, Limit = 2 };
        var handler = new DelegatingTestHandler(req =>
        {
            var query = req.RequestUri!.Query;
            var hasBlobValue = query.Split('&', '?').Contains("extent=withBlobValue");
            var blob = hasBlobValue ? ",\"value\":\"YWJj\"" : string.Empty;
            var isSecondPage = query.Contains("cursor=next", StringComparison.Ordinal);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(isSecondPage
                    ? $"{{\"result\":[{{\"id\":\"s2\",\"submodelElements\":[{{\"modelType\":\"Blob\"{blob}}}]}}]}}"
                    : $"{{\"paging_metadata\":{{\"cursor\":\"next\"}},\"result\":[{{\"id\":\"s1\",\"submodelElements\":[{{\"modelType\":\"Blob\"{blob}}}]}}]}}")
            };
        });
        var sut = CreateSut(handler);

        var result = await sut.ReadAllAsync(EntityKind.Submodel, CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.All(result, entity => Assert.Equal(includesBlobValue, entity.RawJson.Contains("\"value\":\"YWJj\"", StringComparison.Ordinal)));
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, request =>
        {
            var query = request.RequestUri!.Query.Split(['&', '?'], StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(path.Contains("extent=", StringComparison.Ordinal) ? 1 : 0,
                query.Count(part => part.StartsWith("extent=", StringComparison.OrdinalIgnoreCase)));
            if (path.Contains("extent=", StringComparison.Ordinal))
            {
                Assert.Contains(includesBlobValue ? "extent=withBlobValue" : "extent=withoutBlobValue", query);
            }
            Assert.Contains("limit=2", query);
            if (path.Contains("filter=active", StringComparison.Ordinal))
            {
                Assert.Contains("filter=active", query);
            }
        });
        Assert.Contains("cursor=next", handler.Requests[1].RequestUri!.Query);
    }

    [Fact]
    public async Task ReadAllAsync_WhenReadingShells_DoesNotRequestBlobExtent()
    {
        var handler = new DelegatingTestHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[]")
        });
        var sut = CreateSut(handler);

        await sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None);

        Assert.DoesNotContain("extent=", Assert.Single(handler.Requests).RequestUri!.Query, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ReadAllAsync_WhenPathContainsQueryParam_UsesAmpersandForCursor()
    {
        // Arrange
        _configValue.Sources.Shells.Path = "/api/v3.0/shells?filter=active";
        var handler = new DelegatingTestHandler(req =>
        {
            var uri = req.RequestUri?.ToString() ?? string.Empty;
            if (!uri.Contains("cursor=", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"paging_metadata\":{\"cursor\":\"c1\"},\"result\":[{\"id\":\"e1\"}]}")
                };
            }

            Assert.Contains("?filter=active&limit=250&cursor=c1", uri);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"paging_metadata\":{\"cursor\":null},\"result\":[]}")
            };
        });
        var sut = CreateSut(handler);

        // Act
        var result = await sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None);

        // Assert
        Assert.Single(result);
    }

    [Fact]
    public async Task ReadAllAsync_WhenRepeatedCursorEncountered_ThrowsSourceUnavailableException()
    {
        // Arrange
        var handler = new DelegatingTestHandler(req => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"paging_metadata\":{\"cursor\":\"infinite_loop\"},\"result\":[{\"id\":\"e1\"}]}")
        });
        var sut = CreateSut(handler);

        await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None));

        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task ReadPagesAsync_WhenConsumerStops_DoesNotFetchNextPage()
    {
        var handler = new DelegatingTestHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"paging_metadata\":{\"cursor\":\"next\"},\"result\":[{\"id\":\"e1\"}]}")
        });
        var sut = CreateSut(handler);

        await using var pages = sut.ReadPagesAsync(EntityKind.Shell, CancellationToken.None).GetAsyncEnumerator();
        Assert.Empty(handler.Requests);
        Assert.True(await pages.MoveNextAsync());
        Assert.Equal("e1", Assert.Single(pages.Current).Identifier);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task ReadAllAsync_WhenResponseNotArrayOrPagedWrapper_ThrowsSourceUnavailableException()
    {
        // Arrange
        var handler = new DelegatingTestHandler(req => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"unexpected\":\"object\"}")
        });
        var sut = CreateSut(handler);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None));
        Assert.Contains("not a JSON array", ex.Message);
    }

    [Fact]
    public async Task ReadAllAsync_WhenEntityMissingId_ThrowsSourceUnavailableException()
    {
        // Arrange
        var handler = new DelegatingTestHandler(req => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[{\"no_id_here\":\"value\"}]")
        });
        var sut = CreateSut(handler);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None));
        Assert.Contains("missing its 'id'", ex.Message);
    }

    [Fact]
    public async Task ReadAllAsync_WhenHttpReturnsNonSuccessStatus_ThrowsSourceUnavailableException()
    {
        // Arrange
        var handler = new DelegatingTestHandler(req => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var sut = CreateSut(handler);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None));
        Assert.Contains("500", ex.Message);
    }

    [Fact]
    public async Task ReadAllAsync_WhenGenericExceptionThrown_WrapsInSourceUnavailableException()
    {
        // Arrange
        var handler = new DelegatingTestHandler(req => throw new InvalidOperationException("Network reset"));
        var sut = CreateSut(handler);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None));
        Assert.Contains("Network reset", ex.Message);
    }

    [Fact]
    public async Task ReadAllAsync_WhenArrayElementIsNotJsonObject_ThrowsSourceUnavailableException()
    {
        // Arrange
        var handler = new DelegatingTestHandler(req => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[123]")
        });
        var sut = CreateSut(handler);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None));
        Assert.Contains("missing its 'id'", ex.Message);
    }

    [Fact]
    public async Task ReadAllAsync_WhenPagingMetadataIsNotAnObject_TreatsNextCursorAsNull()
    {
        // Arrange
        var handler = new DelegatingTestHandler(req => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"paging_metadata\":\"not_an_object\",\"result\":[{\"id\":\"e1\"}]}")
        });
        var sut = CreateSut(handler);

        // Act
        var result = await sut.ReadAllAsync(EntityKind.Shell, CancellationToken.None);

        // Assert
        Assert.Single(result);
        Assert.Equal("e1", result[0].Identifier);
    }

    [Fact]
    public async Task GetByIdAsync_WhenEndpointDisabled_ThrowsSourceUnavailableException()
    {
        // Arrange
        _configValue.Sources.Shells.Enabled = false;
        var handler = new DelegatingTestHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var sut = CreateSut(handler);

        // Act & Assert
        await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            sut.GetByIdAsync(EntityKind.Shell, "urn:shell:1", CancellationToken.None));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetByIdAsync_WhenEndpointPathIsMissing_ThrowsSourceUnavailableException(string? path)
    {
        // Arrange
        _configValue.Sources.Shells.Path = path!;
        var handler = new DelegatingTestHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var sut = CreateSut(handler);

        // Act & Assert
        await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            sut.GetByIdAsync(EntityKind.Shell, "urn:shell:1", CancellationToken.None));
    }

    [Fact]
    public async Task GetByIdAsync_WhenSourceReturns404_ReturnsNull()
    {
        // Arrange
        var handler = new DelegatingTestHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var sut = CreateSut(handler);

        // Act
        var result = await sut.GetByIdAsync(EntityKind.Shell, "urn:shell:gone", CancellationToken.None);

        // Assert
        Assert.Null(result);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task GetByIdAsync_WhenSourceReturnsEntity_ReturnsParsedEntity()
    {
        // Arrange
        const string json = "{\"id\":\"urn:shell:present\",\"name\":\"still-here\"}";
        var handler = new DelegatingTestHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json)
        });
        var sut = CreateSut(handler);

        // Act
        var result = await sut.GetByIdAsync(EntityKind.Shell, "urn:shell:present", CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("urn:shell:present", result!.Identifier);
        Assert.Equal(json, result.RawJson);
    }

    [Fact]
    public async Task GetByIdAsync_UsesBase64UrlEncodedIdentifierInPath()
    {
        // Arrange
        const string identifier = "urn:shell:present";
        var handler = new DelegatingTestHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"id\":\"urn:shell:present\"}")
        });
        var sut = CreateSut(handler);

        // Act
        _ = await sut.GetByIdAsync(EntityKind.Shell, identifier, CancellationToken.None);

        // Assert
        var expectedSegment = Base64Url.Encode(identifier);
        var uri = handler.Requests[0].RequestUri?.ToString() ?? string.Empty;
        Assert.Contains("/api/v3.0/shells/" + expectedSegment, uri);
    }

    [Theory]
    [InlineData("/api/v3.0/submodels?extent=withBlobValue&filter=active")]
    [InlineData("/api/v3.0/submodels/?extent=withBlobValue")]
    public async Task GetByIdAsync_WhenPathContainsQuery_InsertsIdentifierBeforeQuery(string path)
    {
        const string identifier = "urn:submodel:present";
        _configValue.Sources.Submodels = new EndpointConfig { Enabled = true, Path = path };
        var handler = new DelegatingTestHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"id\":\"urn:submodel:present\"}")
        });
        var sut = CreateSut(handler);

        await sut.GetByIdAsync(EntityKind.Submodel, identifier, CancellationToken.None);

        var uri = Assert.Single(handler.Requests).RequestUri!;
        Assert.Equal("/api/v3.0/submodels/" + Base64Url.Encode(identifier), uri.AbsolutePath);
        Assert.Equal(path[path.IndexOf('?')..], uri.Query);
    }

    [Fact]
    public async Task GetByIdAsync_WhenSourceReturnsServerError_ThrowsSourceUnavailableException()
    {
        // Arrange
        var handler = new DelegatingTestHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var sut = CreateSut(handler);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            sut.GetByIdAsync(EntityKind.Shell, "urn:shell:err", CancellationToken.None));
        Assert.Contains("500", ex.Message);
    }

    [Fact]
    public async Task GetByIdAsync_WhenNetworkFailure_WrapsInSourceUnavailableException()
    {
        // Arrange
        var handler = new DelegatingTestHandler(_ => throw new HttpRequestException("Connection refused"));
        var sut = CreateSut(handler);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            sut.GetByIdAsync(EntityKind.Shell, "urn:shell:err", CancellationToken.None));
        Assert.Contains("Connection refused", ex.Message);
    }

    [Fact]
    public async Task GetByIdAsync_WhenResponseIsNotJsonObject_ThrowsSourceUnavailableException()
    {
        // Arrange
        var handler = new DelegatingTestHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[\"not\",\"an\",\"object\"]")
        });
        var sut = CreateSut(handler);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<SourceUnavailableException>(() =>
            sut.GetByIdAsync(EntityKind.Shell, "urn:shell:1", CancellationToken.None));
        Assert.Contains("not a JSON object", ex.Message);
    }
}
