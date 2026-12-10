using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using DTrackMcp.Core.Connections;

namespace DTrackMcp.Core.DTrack;

/// <summary>One answer of the REST API: the body plus the headers the client needs.</summary>
public sealed record DTrackResponse(string Body, long? TotalCount, bool Deprecated);

/// <summary>
/// HTTP access to one Dependency-Track connection: header X-Api-Key, gzip, keep-alive, at most N parallel
/// requests, timeout per request and one retry on 429/503. GET here; the only writing request
/// (PUT /api/v1/analysis) is built in <see cref="DTrackWriter"/>.
/// </summary>
public sealed class DTrackHttp
{
    public const string ApiKeyHeader = "X-Api-Key";
    public const string DeprecatedHeader = "X-API-Deprecated";
    public const string TotalCountHeader = "X-Total-Count";

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _parallel;
    private readonly TimeSpan _timeout;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private int _requests;

    public DTrackHttp(Connection connection, string apiKey, ServerSettings settings, HttpMessageHandler? handler = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        ConnectionName = connection.Name;
        _http = new HttpClient(handler ?? CreateHandler(), disposeHandler: handler is null)
        {
            BaseAddress = connection.BaseUri,
            Timeout = Timeout.InfiniteTimeSpan,
        };
        _http.DefaultRequestHeaders.Add(ApiKeyHeader, apiKey);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("dtrack-mcp/1.0");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        _parallel = new SemaphoreSlim(Math.Max(1, settings.MaxParallelRequests));
        _timeout = TimeSpan.FromSeconds(Math.Max(1, settings.TimeoutSeconds));
        _delay = delay ?? Task.Delay;
    }

    public string ConnectionName { get; }

    /// <summary>Number of HTTP requests sent (tests).</summary>
    public int RequestCount => _requests;

    /// <summary>Raised for every answer marked X-API-Deprecated (path without query).</summary>
    public event Action<string>? Deprecated;

    private static SocketsHttpHandler CreateHandler() => new()
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        // Company CAs from the Windows certificate store are trusted by the default validation.
    };

    public async Task<JsonNode> GetJsonAsync(string path, IEnumerable<KeyValuePair<string, string?>> query, CancellationToken ct)
    {
        var response = await GetAsync(path, query, ct).ConfigureAwait(false);
        return Parse(response.Body, path);
    }

    public Task<DTrackResponse> GetAsync(string path, IEnumerable<KeyValuePair<string, string?>> query, CancellationToken ct, string? forbiddenHint = null)
    {
        var url = BuildUrl(path, query);
        return SendAsync(() => new HttpRequestMessage(HttpMethod.Get, url), path, forbiddenHint, ct);
    }

    internal JsonNode Parse(string body, string path)
    {
        try
        {
            return JsonNode.Parse(body) ?? throw new JsonException("empty");
        }
        catch (JsonException ex)
        {
            throw new DTrackApiException(DTrackErrorKind.InvalidResponse, $"Dependency-Track ({ConnectionName}) sent an invalid answer for {path} – is the URL the base URL of the API server?", null, ex);
        }
    }

    /// <summary>
    /// Sends one request (built anew for the retry) with the parallel limit, the timeout and one retry on 429/503.
    /// A timeout is never retried. <paramref name="forbiddenHint"/> names the permission a 403 points to.
    /// </summary>
    internal async Task<DTrackResponse> SendAsync(Func<HttpRequestMessage> request, string path, string? forbiddenHint, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            await _parallel.WaitAsync(ct).ConfigureAwait(false);
            HttpResponseMessage response;
            string body;
            var method = HttpMethod.Get;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(_timeout);
                Interlocked.Increment(ref _requests);
                try
                {
                    using var message = request();
                    method = message.Method;
                    response = await _http.SendAsync(message, timeout.Token).ConfigureAwait(false);
                    body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new DTrackApiException(DTrackErrorKind.Timeout, $"Dependency-Track ({ConnectionName}) did not answer within {_timeout.TotalSeconds:0} s ({path}).");
                }
                catch (HttpRequestException ex)
                {
                    throw new DTrackApiException(DTrackErrorKind.Network, $"Dependency-Track ({ConnectionName}) not reachable: {ex.Message}", null, ex);
                }
            }
            finally
            {
                _parallel.Release();
            }

            using (response)
            {
                var status = (int)response.StatusCode;
                if (response.IsSuccessStatusCode)
                {
                    var deprecated = response.Headers.TryGetValues(DeprecatedHeader, out var d) && d.Any(v => v.Equals("true", StringComparison.OrdinalIgnoreCase));
                    if (deprecated)
                    {
                        Deprecated?.Invoke(path);
                    }

                    long? total = response.Headers.TryGetValues(TotalCountHeader, out var t) && long.TryParse(t.FirstOrDefault(), out var n) ? n : null;
                    return new DTrackResponse(body, total, deprecated);
                }

                // 429 means the request was not processed; a 503 may come after a write was applied,
                // so only reads are repeated then (a repeated PUT would add the comment twice).
                if (attempt == 0 && (status == 429 || (status == 503 && method == HttpMethod.Get)))
                {
                    var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2);
                    await _delay(wait > TimeSpan.FromSeconds(10) ? TimeSpan.FromSeconds(10) : wait, ct).ConfigureAwait(false);
                    continue;
                }

                throw Error(status, path, body, forbiddenHint);
            }
        }
    }

    private DTrackApiException Error(int status, string path, string body, string? forbiddenHint)
    {
        var detail = ErrorText(body);
        var suffix = detail is null ? "" : $" Dependency-Track says: {detail}";
        return status switch
        {
            401 => new(DTrackErrorKind.Unauthorized, $"API key for connection {ConnectionName} rejected (401) – expired, revoked or its owner suspended; replace it in DTrack MCP Manager (or: dtrack-mcp connection set-key {ConnectionName}).", status),
            403 => new(DTrackErrorKind.Forbidden, $"No permission (403) on {ConnectionName} for {path} – {forbiddenHint ?? "the API key lacks the permission or portfolio access control denies the project"}.{suffix}", status),
            404 => new(DTrackErrorKind.NotFound, $"Not found (404) on {ConnectionName}: {path}.{suffix}", status),
            400 => new(DTrackErrorKind.BadRequest, $"Dependency-Track ({ConnectionName}) rejected the request (400).{suffix}", status),
            429 => new(DTrackErrorKind.RateLimited, $"Dependency-Track ({ConnectionName}) is rate limiting (429) – try again in a minute.", status),
            >= 500 => new(DTrackErrorKind.Unavailable, $"Dependency-Track ({ConnectionName}) answered {status} – the server has a problem; try again later.", status),
            _ => new(DTrackErrorKind.InvalidResponse, $"Dependency-Track ({ConnectionName}) answered {status} for {path}.{suffix}", status),
        };
    }

    /// <summary>Message of a v1 error (plain text) or a v2 problem detail (title/detail).</summary>
    internal static string? ErrorText(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            var node = JsonNode.Parse(body);
            if (node is JsonObject o)
            {
                var parts = new[] { "title", "detail", "message" }.Select(k => o[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();
                return parts.Count > 0 ? string.Join(" – ", parts) : null;
            }

            return node is JsonValue sv && sv.TryGetValue<string>(out var text) ? Trim(text) : null;
        }
        catch (JsonException)
        {
            return body.TrimStart().StartsWith('<') ? null : Trim(body);
        }

        static string Trim(string s) => s.Length > 300 ? s[..300] + "…" : s.Trim();
    }

    internal static string BuildUrl(string path, IEnumerable<KeyValuePair<string, string?>> query)
    {
        var parts = query.Where(kv => !string.IsNullOrEmpty(kv.Value)).Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value!)).ToList();
        return parts.Count == 0 ? path : path + "?" + string.Join("&", parts);
    }
}
