using System.Text.Json.Nodes;
using DTrackMcp.Core.Connections;

namespace DTrackMcp.Core.DTrack;

/// <summary>Permissions of the API key and what kind of key it is.</summary>
public sealed record KeyIdentity(string Kind, string? Name, IReadOnlyList<string> Permissions);

/// <summary>Read access to Dependency-Track (GET only). Every list is paged to the end.</summary>
public interface IDTrackClient
{
    ServerCapabilities Capabilities { get; }

    /// <summary>All projects the key can see, active and inactive, with parent reference and metrics.</summary>
    Task<IReadOnlyList<DtProject>> ListProjectsAsync(CancellationToken ct);

    /// <summary>The vulnerability, or null when the instance does not know it.</summary>
    Task<DtVulnerability?> GetVulnerabilityAsync(string source, string vulnId, CancellationToken ct);

    Task<IReadOnlyList<DtAffectedProject>> AffectedProjectsAsync(string source, string vulnId, bool excludeInactive, CancellationToken ct);

    /// <summary>Findings of one project; <paramref name="searchText"/> narrows by component name/group or vulnerability ID.</summary>
    Task<IReadOnlyList<DtFinding>> FindingsAsync(string projectUuid, bool includeSuppressed, string? searchText, CancellationToken ct);

    /// <summary>Components by name, group or purl prefix (v2); exact matching is up to the caller.</summary>
    Task<IReadOnlyList<DtComponentHit>> FindComponentsAsync(string? name, string? group, string? purlPrefix, CancellationToken ct);

    /// <summary>Analysis of one finding; <see cref="DtAnalysis.None"/> when none exists.</summary>
    Task<DtAnalysis> GetAnalysisAsync(string projectUuid, string componentUuid, string vulnerabilityUuid, CancellationToken ct);

    Task<IReadOnlyList<DtViolation>> ViolationsAsync(string projectUuid, bool includeSuppressed, CancellationToken ct);

    Task<KeyIdentity> KeyIdentityAsync(CancellationToken ct);
}

/// <summary><see cref="IDTrackClient"/> over the REST API: v2 where the instance offers the function, v1 otherwise.</summary>
public sealed class DTrackClient(DTrackHttp http, ServerCapabilities capabilities, int pageSize = 100, int maxItems = 20_000) : IDTrackClient
{
    public ServerCapabilities Capabilities { get; } = capabilities;

    public DTrackHttp Http => http;

    /// <summary>GET /api/version (no auth needed); refuses versions before 5.</summary>
    public static async Task<string> DetectAsync(DTrackHttp http, CancellationToken ct)
    {
        var node = await http.GetJsonAsync("api/version", [], ct).ConfigureAwait(false);
        var version = DtJson.Str(node, "version");
        if (string.IsNullOrWhiteSpace(version) || DtJson.Str(node, "application") is { } app && !app.Contains("Dependency-Track", StringComparison.OrdinalIgnoreCase))
        {
            throw new DTrackApiException(DTrackErrorKind.InvalidResponse, $"{http.ConnectionName}: /api/version did not answer like Dependency-Track – is the URL the base URL of the API server (not the frontend)?");
        }

        return version;
    }

    public async Task<IReadOnlyList<DtProject>> ListProjectsAsync(CancellationToken ct)
    {
        var items = await PagedV1Async("api/v1/project", [], ct, "VIEW_PORTFOLIO").ConfigureAwait(false);
        return items.Select(DtJson.Project).Where(p => p.Uuid.Length > 0).ToList();
    }

    public async Task<DtVulnerability?> GetVulnerabilityAsync(string source, string vulnId, CancellationToken ct)
    {
        try
        {
            var node = await http.GetJsonAsync($"api/v1/vulnerability/source/{Esc(source)}/vuln/{Esc(vulnId)}", [], ct).ConfigureAwait(false);
            return DtJson.Vulnerability(node);
        }
        catch (DTrackApiException ex) when (ex.Kind == DTrackErrorKind.NotFound)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<DtAffectedProject>> AffectedProjectsAsync(string source, string vulnId, bool excludeInactive, CancellationToken ct)
    {
        var items = await PagedV1Async($"api/v1/vulnerability/source/{Esc(source)}/vuln/{Esc(vulnId)}/projects",
            [new("excludeInactive", excludeInactive ? "true" : null)], ct, "VIEW_PORTFOLIO").ConfigureAwait(false);
        return items.Select(p => new DtAffectedProject(
            DtJson.Str(p, "uuid") ?? "",
            DtJson.Str(p, "name") ?? "",
            DtJson.Str(p, "version"),
            DtJson.Bool(p, "active", true),
            p["affectedComponentUuids"] is JsonArray a ? a.Select(x => x?.GetValue<string>()).OfType<string>().ToList() : [])).ToList();
    }

    public async Task<IReadOnlyList<DtFinding>> FindingsAsync(string projectUuid, bool includeSuppressed, string? searchText, CancellationToken ct)
    {
        var items = await PagedV1Async($"api/v1/finding/project/{Esc(projectUuid)}",
            [new("suppressed", includeSuppressed ? "true" : null), new("searchText", searchText)], ct, "VIEW_VULNERABILITY").ConfigureAwait(false);
        return items.Select(f => DtJson.Finding(f, projectUuid)).ToList();
    }

    public async Task<IReadOnlyList<DtComponentHit>> FindComponentsAsync(string? name, string? group, string? purlPrefix, CancellationToken ct)
    {
        var items = await PagedV2Async("api/v2/components",
            [new("name_contains", name), new("group_contains", group), new("purl_prefix", purlPrefix)], ct, "VIEW_PORTFOLIO").ConfigureAwait(false);
        return items.Select(c => new DtComponentHit(
            DtJson.Component(c),
            DtJson.Str(c["project"], "uuid") ?? "",
            DtJson.Str(c["project"], "name") ?? "",
            DtJson.Str(c["project"], "version"))).Where(h => h.ProjectUuid.Length > 0).ToList();
    }

    public async Task<DtAnalysis> GetAnalysisAsync(string projectUuid, string componentUuid, string vulnerabilityUuid, CancellationToken ct)
    {
        try
        {
            var node = await http.GetJsonAsync("api/v1/analysis",
                [new("project", projectUuid), new("component", componentUuid), new("vulnerability", vulnerabilityUuid)], ct).ConfigureAwait(false);
            return DtJson.Analysis(node);
        }
        catch (DTrackApiException ex) when (ex.Kind == DTrackErrorKind.NotFound)
        {
            return DtAnalysis.None;
        }
    }

    public async Task<IReadOnlyList<DtViolation>> ViolationsAsync(string projectUuid, bool includeSuppressed, CancellationToken ct)
    {
        var items = await PagedV1Async($"api/v1/violation/project/{Esc(projectUuid)}",
            [new("suppressed", includeSuppressed ? "true" : null)], ct, "VIEW_POLICY_VIOLATION").ConfigureAwait(false);
        return items.Select(DtJson.Violation).ToList();
    }

    /// <summary>
    /// Service-account keys (5.2+) answer GET /api/v1/user/self/permissions; team keys get 401 there and
    /// answer GET /api/v1/team/self instead.
    /// </summary>
    public async Task<KeyIdentity> KeyIdentityAsync(CancellationToken ct)
    {
        if (Capabilities.HasServiceAccounts)
        {
            try
            {
                var perms = await http.GetJsonAsync("api/v1/user/self/permissions", [], ct).ConfigureAwait(false);
                if (perms is JsonArray arr)
                {
                    var names = arr.Select(p => p is JsonObject o ? DtJson.Str(o, "name") : p?.GetValue<string>()).OfType<string>().ToList();
                    return new KeyIdentity("service account", null, names);
                }
            }
            catch (DTrackApiException ex) when (ex.Kind is DTrackErrorKind.Unauthorized or DTrackErrorKind.BadRequest or DTrackErrorKind.NotFound or DTrackErrorKind.Forbidden)
            {
                // A team key: fall through.
            }
        }

        var team = await http.GetJsonAsync("api/v1/team/self", [], ct).ConfigureAwait(false);
        var list = team["permissions"] is JsonArray p2 ? p2.Select(p => p is JsonObject o ? DtJson.Str(o, "name") : p?.GetValue<string>()).OfType<string>().ToList() : [];
        return new KeyIdentity("team", DtJson.Str(team, "name"), list);
    }

    /// <summary>
    /// v1 paging: pageNumber and pageSize always together; continues until X-Total-Count is reached or a page
    /// comes back empty, so a server-side page cap never cuts the list silently.
    /// </summary>
    internal async Task<IReadOnlyList<JsonNode>> PagedV1Async(string path, IReadOnlyList<KeyValuePair<string, string?>> query, CancellationToken ct, string? permission = null)
    {
        var all = new List<JsonNode>();
        for (var page = 1; ; page++)
        {
            var q = query.Concat([new("pageNumber", page.ToString(System.Globalization.CultureInfo.InvariantCulture)), new("pageSize", pageSize.ToString(System.Globalization.CultureInfo.InvariantCulture))]);
            var response = await http.GetAsync(path, q, ct, permission is null ? null : $"the API key needs {permission}").ConfigureAwait(false);
            var items = DtJson.Items(http.Parse(response.Body, path)).ToList();
            all.AddRange(items);
            CheckSize(all.Count, path);
            if (items.Count == 0 || (response.TotalCount is { } total ? all.Count >= total : items.Count < pageSize))
            {
                return all;
            }
        }
    }

    /// <summary>v2 paging: limit + page_token until no next_page_token comes back.</summary>
    internal async Task<IReadOnlyList<JsonNode>> PagedV2Async(string path, IReadOnlyList<KeyValuePair<string, string?>> query, CancellationToken ct, string? permission = null)
    {
        var all = new List<JsonNode>();
        string? token = null;
        do
        {
            var q = query.Concat([new("limit", Math.Min(1000, Math.Max(pageSize, 100)).ToString(System.Globalization.CultureInfo.InvariantCulture)), new("page_token", token)]);
            var response = await http.GetAsync(path, q, ct, permission is null ? null : $"the API key needs {permission}").ConfigureAwait(false);
            var node = http.Parse(response.Body, path);
            all.AddRange(DtJson.Items(node));
            CheckSize(all.Count, path);
            token = DtJson.Str(node, "next_page_token");
        }
        while (!string.IsNullOrEmpty(token));

        return all;
    }

    private void CheckSize(int count, string path)
    {
        if (count > maxItems)
        {
            throw new DTrackApiException(DTrackErrorKind.TooLarge, $"{path} returned more than {maxItems} items on {http.ConnectionName} – narrow the request (a node, a project) or raise MaxListItems in config.json.");
        }
    }

    private static string Esc(string s) => Uri.EscapeDataString(s);
}
