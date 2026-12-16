using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Jellyfin.Plugin.HomeSectionsPlus.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeSectionsPlus.Modules.Streamystats;

/// <summary>
/// Result of a call to <see cref="StreamystatsClient.GetRecommendationsAsync"/>.
/// Always non-null; <see cref="Success"/> is false on any transport or protocol error.
/// </summary>
public sealed record StreamystatsResult(
    string RequestUri,
    bool Success,
    int? StatusCode,
    IReadOnlyList<StreamystatsRecommendation> Recommendations,
    string? Error)
{
    /// <summary>Gets the recommended Jellyfin item ids, in Streamystats order.</summary>
    public IReadOnlyList<string> Ids => Recommendations.Select(r => r.Id).ToArray();
}

/// <summary>
/// Thin, fault-tolerant HTTP client for the Streamystats <c>/api/recommendations</c> endpoint.
/// Never throws; failures are logged and surfaced as <see cref="StreamystatsResult.Success"/> = false.
/// </summary>
public sealed class StreamystatsClient
{
    /// <summary>Named <see cref="HttpClient"/> registered in <c>PluginServiceRegistrator</c>.</summary>
    public const string HttpClientName = "HomeSectionsPlus.Streamystats";

    private const int RequestTimeoutSeconds = 15;

    private static readonly ConcurrentDictionary<string, CacheEntry> _cache = new();
    private static readonly ConcurrentDictionary<string, int> _serverIdCache = new();

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<StreamystatsClient> _logger;

    private sealed record CacheEntry(DateTimeOffset Expires, IReadOnlyList<StreamystatsRecommendation> Recommendations);

    /// <summary>
    /// Drops all cached recommendation lists and resolved server ids. Called when the plugin
    /// configuration is saved, so a new URL, token, limit or range takes effect immediately.
    /// </summary>
    public static void ClearCache()
    {
        _cache.Clear();
        _serverIdCache.Clear();
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamystatsClient"/> class.
    /// </summary>
    public StreamystatsClient(IHttpClientFactory httpClientFactory, ILogger<StreamystatsClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>
    /// Fetches recommendations for <paramref name="userId"/>.
    /// </summary>
    /// <param name="userId">The Jellyfin user the recommendations are for (sent as <c>targetUserId</c>).</param>
    /// <param name="type">Streamystats <c>type</c> value: <c>Movie</c>, <c>Series</c> or <c>all</c>.</param>
    /// <param name="jellyfinSystemId">This Jellyfin server's <c>SystemId</c>, used to resolve the Streamystats <c>serverId</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<StreamystatsResult> GetRecommendationsAsync(
        Guid userId,
        string type,
        string jellyfinSystemId,
        CancellationToken cancellationToken)
    {
        PluginConfiguration config = Plugin.Config;

        if (string.IsNullOrWhiteSpace(config.StreamystatsUrl))
        {
            _logger.LogWarning("Streamystats URL is not configured; returning no recommendations.");
            return Failure("(unconfigured)", null, "Streamystats URL not configured");
        }

        if (string.IsNullOrWhiteSpace(config.StreamystatsAdminToken))
        {
            _logger.LogWarning("Streamystats admin token is not configured; returning no recommendations.");
            return Failure("(unconfigured)", null, "Admin token not configured");
        }

        string adminToken = config.StreamystatsAdminToken;
        int limit = Math.Clamp(config.StreamystatsLimit, 1, 100);
        string format = config.StreamystatsShowMatchPercentage ? "full" : "ids";
        // Streamystats stores Jellyfin user ids in the 32-char ("N") form and only matches that.
        string userIdParam = userId.ToString("N", CultureInfo.InvariantCulture);
        string range = string.IsNullOrWhiteSpace(config.StreamystatsRange) ? "all" : config.StreamystatsRange;
        string baseUrl = config.StreamystatsUrl.TrimEnd('/');
        string requestUri = $"{baseUrl}/api/recommendations";

        try
        {
            using HttpClient client = _httpClientFactory.CreateClient(HttpClientName);
            client.Timeout = TimeSpan.FromSeconds(RequestTimeoutSeconds);

            int? serverId = await ResolveServerIdAsync(client, baseUrl, adminToken, jellyfinSystemId, cancellationToken)
                .ConfigureAwait(false);
            if (serverId is null)
            {
                return Failure($"{baseUrl}/api/servers", null, "Could not resolve Streamystats serverId");
            }

            requestUri = string.Format(
                CultureInfo.InvariantCulture,
                "{0}/api/recommendations?serverId={1}&limit={2}&type={3}&range={4}&format={5}&targetUserId={6}",
                baseUrl,
                serverId.Value,
                limit,
                Uri.EscapeDataString(type),
                Uri.EscapeDataString(range),
                format,
                Uri.EscapeDataString(userIdParam));

            int ttl = Math.Max(0, config.StreamystatsCacheTtlSeconds);
            string cacheKey = string.Create(CultureInfo.InvariantCulture, $"{serverId.Value}|{userIdParam}|{type}|{format}|{limit}|{range}");

            if (ttl > 0
                && _cache.TryGetValue(cacheKey, out CacheEntry? cached)
                && cached.Expires > DateTimeOffset.UtcNow)
            {
                _logger.LogInformation(
                    "Streamystats: type={Type} user={User} -> {Count} recommendation(s) (cached).",
                    type,
                    userIdParam,
                    cached.Recommendations.Count);
                return new StreamystatsResult(requestUri, true, null, cached.Recommendations, null);
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "MediaBrowser",
                string.Format(CultureInfo.InvariantCulture, "Token=\"{0}\"", adminToken));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using HttpResponseMessage response = await client
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                .ConfigureAwait(false);

            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Streamystats returned {StatusCode} for type={Type}. Body (truncated): {Body}",
                    (int)response.StatusCode,
                    type,
                    Truncate(body, 300));
                return Failure(requestUri, (int)response.StatusCode, $"HTTP {(int)response.StatusCode}");
            }

            IReadOnlyList<StreamystatsRecommendation> recs;
            try
            {
                recs = Parse(body, type);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Failed to parse Streamystats response for type={Type}.", type);
                return Failure(requestUri, (int)response.StatusCode, "Invalid JSON");
            }

            _logger.LogInformation(
                "Streamystats: type={Type} user={User} format={Format} -> {Count} recommendation(s).",
                type,
                userIdParam,
                format,
                recs.Count);

            if (ttl > 0)
            {
                _cache[cacheKey] = new CacheEntry(DateTimeOffset.UtcNow.AddSeconds(ttl), recs);
            }

            return new StreamystatsResult(requestUri, true, (int)response.StatusCode, recs, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Streamystats request timed out after {Timeout}s (type={Type}).", RequestTimeoutSeconds, type);
            return Failure(requestUri, null, "Timeout");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Streamystats request failed (type={Type}).", type);
            return Failure(requestUri, null, ex.Message);
        }
    }

    private static StreamystatsResult Failure(string uri, int? status, string error) =>
        new(uri, false, status, Array.Empty<StreamystatsRecommendation>(), error);

    /// <summary>
    /// Resolves the Streamystats <c>serverId</c> for this Jellyfin server by matching
    /// <c>GET /api/servers[].jellyfinId</c> against our <paramref name="jellyfinSystemId"/>.
    /// Falls back to the only server if exactly one is registered. Result is cached process-wide.
    /// </summary>
    private async Task<int?> ResolveServerIdAsync(
        HttpClient client,
        string baseUrl,
        string token,
        string jellyfinSystemId,
        CancellationToken cancellationToken)
    {
        string wanted = NormalizeId(jellyfinSystemId);
        string cacheKey = string.Concat(baseUrl, "|", wanted);

        if (_serverIdCache.TryGetValue(cacheKey, out int known))
        {
            return known;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/api/servers");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "MediaBrowser",
            string.Format(CultureInfo.InvariantCulture, "Token=\"{0}\"", token));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using HttpResponseMessage response = await client
            .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Streamystats: GET /api/servers returned {StatusCode}; cannot resolve serverId.", (int)response.StatusCode);
            return null;
        }

        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        JsonElement list;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            list = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            _logger.LogWarning("Streamystats: GET /api/servers returned invalid JSON; cannot resolve serverId.");
            return null;
        }

        if (list.ValueKind == JsonValueKind.Object && list.TryGetProperty("data", out JsonElement inner))
        {
            list = inner;
        }

        if (list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        int? onlyId = null;
        int serverCount = 0;

        foreach (JsonElement server in list.EnumerateArray())
        {
            serverCount++;

            if (!server.TryGetProperty("id", out JsonElement idEl) || !idEl.TryGetInt32(out int id))
            {
                continue;
            }

            onlyId ??= id;

            string? jellyfinId = server.TryGetProperty("jellyfinId", out JsonElement jfEl) && jfEl.ValueKind == JsonValueKind.String
                ? jfEl.GetString()
                : null;

            if (jellyfinId is not null && NormalizeId(jellyfinId) == wanted)
            {
                _serverIdCache[cacheKey] = id;
                _logger.LogInformation(
                    "Streamystats: resolved this Jellyfin server (systemId {SystemId}) to serverId {ServerId}.",
                    wanted,
                    id);
                return id;
            }
        }

        if (serverCount == 1 && onlyId is not null)
        {
            _serverIdCache[cacheKey] = onlyId.Value;
            _logger.LogInformation(
                "Streamystats: no jellyfinId matched systemId {SystemId}, but only one server is registered; using serverId {ServerId}.",
                wanted,
                onlyId.Value);
            return onlyId;
        }

        _logger.LogWarning(
            "Streamystats: could not resolve serverId ({Count} server(s) registered, none matching systemId {SystemId}).",
            serverCount,
            wanted);
        return null;
    }

    private static string NormalizeId(string value) =>
        value.Replace("-", string.Empty, StringComparison.Ordinal).Trim().ToLowerInvariant();

    /// <summary>
    /// Parses both <c>format=ids</c> (<c>data.movies</c>/<c>data.series</c> are string arrays) and
    /// <c>format=full</c> (arrays of objects carrying an id and a similarity/score) defensively.
    /// </summary>
    private IReadOnlyList<StreamystatsRecommendation> Parse(string body, string type)
    {
        using JsonDocument doc = JsonDocument.Parse(body);
        JsonElement root = doc.RootElement;

        if (!root.TryGetProperty("data", out JsonElement data))
        {
            return Array.Empty<StreamystatsRecommendation>();
        }

        IEnumerable<JsonElement> elements;
        bool flatArray = false;

        switch (data.ValueKind)
        {
            // format=ids: { "data": { "movies": ["id", …], "series": [ … ] } }
            case JsonValueKind.Object:
                elements = type switch
                {
                    "Movie" => EnumerateArray(data, "movies"),
                    "Series" => EnumerateArray(data, "series"),
                    _ => EnumerateArray(data, "movies").Concat(EnumerateArray(data, "series"))
                };
                break;

            // format=full: { "data": [ { "item": { "id", "type" }, "similarity", … } ] }
            case JsonValueKind.Array:
                elements = data.EnumerateArray();
                flatArray = true;
                break;

            default:
                return Array.Empty<StreamystatsRecommendation>();
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<StreamystatsRecommendation>();

        foreach (JsonElement el in elements)
        {
            (string? id, string? itemType, double? similarity) = ReadRecommendation(el);
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            // A flat array is not pre-split by media type, so honour the filter ourselves.
            if (flatArray
                && itemType is not null
                && (type == "Movie" || type == "Series")
                && !string.Equals(itemType, type, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            id = id.Trim();
            if (seen.Add(id))
            {
                result.Add(new StreamystatsRecommendation(id, similarity));
            }
        }

        return result;
    }

    private static IEnumerable<JsonElement> EnumerateArray(JsonElement parent, string name)
    {
        if (parent.TryGetProperty(name, out JsonElement arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in arr.EnumerateArray())
            {
                yield return item;
            }
        }
    }

    private static (string? Id, string? ItemType, double? Similarity) ReadRecommendation(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.String)
        {
            return (el.GetString(), null, null);
        }

        if (el.ValueKind != JsonValueKind.Object)
        {
            return (null, null, null);
        }

        string? id =
            GetString(el, "id")
            ?? GetString(el, "jellyfinId")
            ?? GetString(el, "itemId")
            ?? GetString(el, "Id")
            ?? GetNestedString(el, "item", "id")
            ?? GetNestedString(el, "item", "Id");

        string? itemType =
            GetNestedString(el, "item", "type")
            ?? GetString(el, "type");

        double? similarity =
            GetDouble(el, "similarity")
            ?? GetDouble(el, "similarityScore")
            ?? GetDouble(el, "score")
            ?? GetDouble(el, "match");

        // Normalise: some APIs return 0-100 rather than 0-1.
        if (similarity is > 1.0 and <= 100.0)
        {
            similarity /= 100.0;
        }

        return (id, itemType, similarity);
    }

    private static string? GetString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static string? GetNestedString(JsonElement obj, string outer, string inner) =>
        obj.TryGetProperty(outer, out JsonElement o) && o.ValueKind == JsonValueKind.Object
            ? GetString(o, inner)
            : null;

    private static double? GetDouble(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out JsonElement v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.Number when v.TryGetDouble(out double d) => d,
            JsonValueKind.String when double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) => d,
            _ => null
        };
    }

    private static string Truncate(string value, int max) =>
        string.IsNullOrEmpty(value) || value.Length <= max ? value : value[..max] + "…";
}
