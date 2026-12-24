using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;

using AAS.TwinEngine.ExportService.ApplicationLogic.Exceptions;
using AAS.TwinEngine.ExportService.ApplicationLogic.Services.Export;
using AAS.TwinEngine.ExportService.DomainModel;
using AAS.TwinEngine.ExportService.ServiceConfiguration.Config;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AAS.TwinEngine.ExportService.Infrastructure.Http.Clients;

/// <summary>
/// Fetches all entities of a given kind from the configured source endpoint. Handles both
/// plain JSON arrays and paged responses shaped as <c>{ "paging_metadata": { "cursor": ... }, "result": [...] }</c>,
/// following cursors until the source reports no continuation.
/// </summary>
public sealed class SourceEntityHttpClient(
    IHttpClientFactory httpClientFactory,
    IOptions<ExportServiceConfig> config,
    ILogger<SourceEntityHttpClient> logger) : ISourceEntityReader
{
    // Hard cap to prevent runaway loops if a broken source keeps returning the same cursor.
    private const int MaxPagesPerRead = 10_000;

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IOptions<ExportServiceConfig> _config = config;
    private readonly ILogger<SourceEntityHttpClient> _logger = logger;

    public async Task<IReadOnlyList<SourceEntity>> ReadAllAsync(EntityKind kind, CancellationToken cancellationToken)
    {
        var entities = new List<SourceEntity>();
        await foreach (var page in ReadPagesAsync(kind, cancellationToken).ConfigureAwait(false))
        {
            entities.AddRange(page);
        }

        return entities;
    }

    public async IAsyncEnumerable<IReadOnlyList<SourceEntity>> ReadPagesAsync(
        EntityKind kind,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var endpoint = EndpointResolver.SourceEndpoint(kind, _config.Value.Sources);
        if (!endpoint.Enabled)
        {
            _logger.LogInformation("Source endpoint for {EntityKind} is disabled. Returning empty list.", kind);
            yield break;
        }

        if (string.IsNullOrWhiteSpace(endpoint.Path))
        {
            throw new SourceUnavailableException($"Source endpoint path for {kind} is not configured.");
        }

        using var client = _httpClientFactory.CreateClient(EndpointResolver.SourceClientName(kind));
        string? cursor = null;
        var seenCursors = new HashSet<string>(StringComparer.Ordinal);

        for (var page = 0; page < MaxPagesPerRead; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var delayMilliseconds = _config.Value.Performance.SourcePageRequestDelayMilliseconds;
            if (page > 0 && delayMilliseconds > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(delayMilliseconds), cancellationToken).ConfigureAwait(false);
            }

            var (entities, nextCursor) = await ReadPageAsync(client, kind, endpoint, cursor, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(nextCursor) && !seenCursors.Add(nextCursor))
            {
                throw new SourceUnavailableException($"Source for {kind} returned a repeated pagination cursor.");
            }

            yield return entities;

            if (string.IsNullOrEmpty(nextCursor))
            {
                yield break;
            }

            cursor = nextCursor;
        }

        throw new SourceUnavailableException(
            $"Source read for {kind} exceeded the {MaxPagesPerRead}-page safety cap.");
    }

    private static async Task<(IReadOnlyList<SourceEntity> Entities, string? NextCursor)> ReadPageAsync(
        HttpClient client,
        EntityKind kind,
        EndpointConfig endpoint,
        string? cursor,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(client.Timeout);

        try
        {
            var requestUri = new Uri(BuildPageUri(endpoint.Path, endpoint.Limit, cursor), UriKind.RelativeOrAbsolute);
            using var response = await client.GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new SourceUnavailableException(
                    $"Source read for {kind} failed with status {(int)response.StatusCode}.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token).ConfigureAwait(false);
            return ParsePage(document.RootElement);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new SourceUnavailableException(
                $"Source read for {kind} failed: {ex.Message}", ex);
        }
    }

    public async Task<SourceEntity?> GetByIdAsync(EntityKind kind, string identifier, CancellationToken cancellationToken)
    {
        var endpoint = EndpointResolver.SourceEndpoint(kind, _config.Value.Sources);
        if (!endpoint.Enabled)
        {
            // Cannot verify against a disabled source — treat as unavailable so the caller skips deletion.
            throw new SourceUnavailableException(
                $"Source endpoint for {kind} is disabled; cannot verify deletion candidate '{identifier}'.");
        }

        if (string.IsNullOrWhiteSpace(endpoint.Path))
        {
            throw new SourceUnavailableException($"Source endpoint path for {kind} is not configured.");
        }

        using var client = _httpClientFactory.CreateClient(EndpointResolver.SourceClientName(kind));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(client.Timeout);
        var requestUri = new Uri(BuildItemUri(endpoint.Path, identifier), UriKind.RelativeOrAbsolute);

        try
        {
            using var response = await client.GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                // Source confirms the entity no longer exists.
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new SourceUnavailableException(
                    $"Source GET-by-id for {kind} '{identifier}' failed with status {(int)response.StatusCode}.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token).ConfigureAwait(false);
            return ParseSingle(document.RootElement, identifier);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new SourceUnavailableException(
                $"Source GET-by-id for {kind} '{identifier}' failed: {ex.Message}", ex);
        }
    }

    private static string BuildItemUri(string basePath, string identifier)
    {
        var encodedId = Base64Url.Encode(identifier);
        var queryIndex = basePath.IndexOf('?', StringComparison.Ordinal);
        var path = queryIndex < 0 ? basePath : basePath[..queryIndex];
        var query = queryIndex < 0 ? string.Empty : basePath[queryIndex..];
        return path.TrimEnd('/') + "/" + encodedId + query;
    }

    private static SourceEntity ParseSingle(JsonElement root, string fallbackIdentifier)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new SourceUnavailableException("Source GET-by-id response was not a JSON object.");
        }

        var identifier = ExtractIdentifier(root) ?? fallbackIdentifier;
        return new SourceEntity(identifier, root.GetRawText());
    }

    private static string BuildPageUri(string basePath, int limit, string? cursor)
    {
        var separator = basePath.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        var requestUri = $"{basePath}{separator}limit={limit}";
        if (string.IsNullOrEmpty(cursor))
        {
            return requestUri;
        }

        var encoded = Uri.EscapeDataString(cursor);
        return $"{requestUri}&cursor={encoded}";
    }

    private static (IReadOnlyList<SourceEntity> Entities, string? NextCursor) ParsePage(JsonElement root)
    {
        var array = root.ValueKind switch
        {
            JsonValueKind.Array => root,
            JsonValueKind.Object when root.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Array => result,
            _ => default
        };

        if (array.ValueKind != JsonValueKind.Array)
        {
            throw new SourceUnavailableException("Source response was not a JSON array or paged wrapper.");
        }

        var entities = new List<SourceEntity>(array.GetArrayLength());
        foreach (var element in array.EnumerateArray())
        {
            var identifier = ExtractIdentifier(element);
            if (string.IsNullOrEmpty(identifier))
            {
                throw new SourceUnavailableException("Source entity is missing its 'id' property.");
            }

            var raw = element.GetRawText();
            entities.Add(new SourceEntity(identifier, raw));
        }

        return (entities, ExtractNextCursor(root));
    }

    private static string? ExtractNextCursor(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!root.TryGetProperty("paging_metadata", out var paging) || paging.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!paging.TryGetProperty("cursor", out var cursorProp) || cursorProp.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var cursor = cursorProp.GetString();
        return string.IsNullOrEmpty(cursor) ? null : cursor;
    }

    private static string? ExtractIdentifier(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (element.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String)
        {
            return idProp.GetString();
        }

        if (element.TryGetProperty("identification", out var identification) &&
            identification.ValueKind == JsonValueKind.Object &&
            identification.TryGetProperty("id", out var innerId) &&
            innerId.ValueKind == JsonValueKind.String)
        {
            return innerId.GetString();
        }

        return null;
    }
}

