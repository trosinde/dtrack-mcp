using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DTrackSimulator;

/// <summary>One accepted PUT /api/v1/analysis (test data only).</summary>
public sealed record SimWrite(string Project, string Component, string Vulnerability, string? State, string? Comment, string KeyName);

/// <summary>One request the simulator answered (the key itself is never recorded).</summary>
public sealed record SimRequest(string Method, string Path, string Query, int Status, string? KeyName);

/// <summary>
/// Dependency-Track REST API simulator (the endpoints the MCP server uses), as an ASP.NET Minimal API.
/// Behaves like the real server where the MCP server depends on it: X-Api-Key, team and service-account
/// keys, permissions and portfolio access control, v1 paging with X-Total-Count, v2 paging with
/// page tokens, 404 "No analysis exists.", the deprecation header. Faults on demand.
/// </summary>
public sealed class Simulator : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly ConcurrentQueue<SimRequest> _requests = new();
    private readonly ConcurrentQueue<SimWrite> _writes = new();
    private readonly Lock _gate = new();
    private long _clock = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private Simulator(WebApplication app, SimulatorOptions options, SimData data)
    {
        _app = app;
        Options = options;
        Data = data;
    }

    public SimulatorOptions Options { get; }

    public SimData Data { get; }

    public FaultQueue Faults { get; } = new();

    /// <summary>http://127.0.0.1:port/ – with trailing slash.</summary>
    public Uri BaseUrl { get; private set; } = new("http://127.0.0.1/");

    public IReadOnlyList<SimRequest> Requests => _requests.ToArray();

    public void ClearRequests() => _requests.Clear();

    public IReadOnlyList<SimWrite> Writes => _writes.ToArray();

    public void ClearWrites() => _writes.Clear();

    /// <summary>Simulates someone changing an analysis in Dependency-Track (adds a comment).</summary>
    public void Touch(string componentUuid, string vulnId)
    {
        lock (_gate)
        {
            var v = Data.Vuln(vulnId) ?? throw new ArgumentException("unknown vulnerability", nameof(vulnId));
            Data.Analysis(componentUuid, v.Uuid).Comments.Add((++_clock, "Max Muster", "Edited in Dependency-Track."));
        }
    }

    public static async Task<Simulator> StartAsync(SimulatorOptions? options = null, string url = "http://127.0.0.1:0", CancellationToken ct = default)
    {
        options ??= new SimulatorOptions();
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(url);
        var app = builder.Build();
        var sim = new Simulator(app, options, SimData.Sample(options.BulkProjects));
        sim.Map();
        await app.StartAsync(ct).ConfigureAwait(false);
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        sim.BaseUrl = new Uri(address.TrimEnd('/') + "/");
        return sim;
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync().ConfigureAwait(false);
        await _app.DisposeAsync().ConfigureAwait(false);
    }

    private sealed class Reply(int status, JsonNode? body, long? total = null, bool deprecated = false, string? text = null)
    {
        public int Status { get; } = status;

        public JsonNode? Body { get; } = body;

        public long? Total { get; } = total;

        public bool Deprecated { get; } = deprecated;

        public string? Text { get; } = text;
    }

    private static Reply Ok(JsonNode body) => new(200, body);

    private static Reply Text(int status, string text) => new(status, null, text: text);

    private void Map()
    {
        _app.MapPost("/_sim/faults", async (HttpContext ctx) =>
        {
            var f = await JsonSerializer.DeserializeAsync<Fault>(ctx.Request.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web)).ConfigureAwait(false);
            if (f is not null)
            {
                Faults.Enqueue(f);
            }

            return Results.NoContent();
        });
        _app.Map("/api/{**rest}", Handle);
    }

    private async Task Handle(HttpContext ctx)
    {
        if (Options.Latency > TimeSpan.Zero)
        {
            await Task.Delay(Options.Latency).ConfigureAwait(false);
        }

        var path = ctx.Request.Path.Value ?? "";
        var key = ctx.Request.Headers["X-Api-Key"].ToString();
        Options.Keys.TryGetValue(key, out var profile);
        Reply reply;
        if (Faults.Take(path) is { } fault)
        {
            reply = await ApplyFault(fault, ctx).ConfigureAwait(false);
            if (reply.Status == 0)
            {
                return;
            }
        }
        else
        {
            string? body = null;
            if (ctx.Request.Method is "PUT" or "POST")
            {
                using var reader = new StreamReader(ctx.Request.Body);
                body = await reader.ReadToEndAsync().ConfigureAwait(false);
            }

            lock (_gate)
            {
                reply = Route(ctx.Request.Method, path, ctx.Request.Query, profile, body);
            }
        }

        _requests.Enqueue(new SimRequest(ctx.Request.Method, path, ctx.Request.QueryString.Value ?? "", reply.Status, profile?.Name));
        ctx.Response.StatusCode = reply.Status;
        if (reply.Total is { } t)
        {
            ctx.Response.Headers["X-Total-Count"] = t.ToString(CultureInfo.InvariantCulture);
        }

        if (reply.Deprecated)
        {
            ctx.Response.Headers["X-API-Deprecated"] = "true";
        }

        if (reply.Body is not null)
        {
            ctx.Response.ContentType = "application/json";
            await ctx.Response.WriteAsync(reply.Body.ToJsonString()).ConfigureAwait(false);
        }
        else if (reply.Text is not null)
        {
            ctx.Response.ContentType = "text/plain";
            await ctx.Response.WriteAsync(reply.Text).ConfigureAwait(false);
        }
    }

    private static async Task<Reply> ApplyFault(Fault f, HttpContext ctx)
    {
        switch (f.Kind)
        {
            case FaultKind.Unauthorized:
                return new Reply(401, null);
            case FaultKind.Forbidden:
                return new Reply(403, null);
            case FaultKind.NotFound:
                return Text(404, "The resource could not be found.");
            case FaultKind.TooManyRequests:
                ctx.Response.Headers["Retry-After"] = f.RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);
                return new Reply(429, null);
            case FaultKind.Unavailable:
                return new Reply(503, null);
            case FaultKind.Slow:
                await Task.Delay(f.DelayMilliseconds).ConfigureAwait(false);
                return new Reply(0, null);
            default:
                ctx.Abort();
                return new Reply(0, null);
        }
    }

    private Reply Route(string method, string path, IQueryCollection q, KeyProfile? key, string? body)
    {
        if (method == "GET" && path == "/api/version")
        {
            return Ok(new JsonObject { ["application"] = "Dependency-Track", ["version"] = Options.Version, ["timestamp"] = "2026-11-01T00:00:00Z" });
        }

        if (key is null || key.Expired)
        {
            return new Reply(401, null);
        }

        bool Has(string p) => key.Permissions.Contains(p) || (p == "VULNERABILITY_ANALYSIS_UPDATE" && key.Permissions.Contains("VULNERABILITY_ANALYSIS"));
        bool Sees(string uuid) => key.Visible is null || key.Visible.Contains(uuid);
        var parts = path.TrimEnd('/').Split('/', StringSplitOptions.RemoveEmptyEntries);

        // parts[0] = api, parts[1] = v1|v2
        if (method == "PUT" && path == "/api/v1/analysis")
        {
            return Has("VULNERABILITY_ANALYSIS_UPDATE") ? PutAnalysis(body, key, Sees) : new Reply(403, null);
        }

        if (method != "GET")
        {
            return new Reply(405, null);
        }

        switch (parts)
        {
            case ["api", "v1", "user", "self", "permissions"]:
                return key.Kind == "service account" && Options.HasServiceAccounts
                    ? Ok(new JsonArray(key.Permissions.Select(p => (JsonNode)new JsonObject { ["name"] = p }).ToArray()))
                    : new Reply(401, null);
            case ["api", "v1", "team", "self"]:
                return key.Kind == "team"
                    ? Ok(new JsonObject { ["uuid"] = "5e000000-0000-4000-8000-000000000001", ["name"] = key.Name, ["permissions"] = new JsonArray(key.Permissions.Select(p => (JsonNode)new JsonObject { ["name"] = p }).ToArray()) })
                    : new Reply(401, null);
            case ["api", "v1", "project"]:
                return !Has("VIEW_PORTFOLIO") ? new Reply(403, null)
                    : Page(q, Data.Projects.Where(p => Sees(p.Uuid)).Select(p => (JsonNode)ProjectJson(p, Sees)).ToList());
            case ["api", "v1", "vulnerability", "source", var source, "vuln", var id]:
            {
                if (!Has("VIEW_VULNERABILITY"))
                {
                    return new Reply(403, null);
                }

                var v = Data.Vulns.FirstOrDefault(x => x.Source == source && x.VulnId.Equals(id, StringComparison.OrdinalIgnoreCase));
                return v is null ? Text(404, "The vulnerability could not be found.") : Ok(VulnJson(v));
            }

            case ["api", "v1", "vulnerability", "source", var source, "vuln", var id, "projects"]:
            {
                if (!Has("VIEW_PORTFOLIO"))
                {
                    return new Reply(403, null);
                }

                var v = Data.Vulns.FirstOrDefault(x => x.Source == source && x.VulnId.Equals(id, StringComparison.OrdinalIgnoreCase));
                var excludeInactive = q["excludeInactive"] == "true";
                var list = v is null ? [] : Data.Components.Where(c => Data.VulnsOf(c).Contains(v))
                    .GroupBy(c => c.Project)
                    .Select(g => (Project: Data.Project(g.Key)!, Comps: g.ToList()))
                    .Where(x => Sees(x.Project.Uuid) && (!excludeInactive || x.Project.Active))
                    .Select(x => (JsonNode)new JsonObject
                    {
                        ["uuid"] = x.Project.Uuid,
                        ["name"] = x.Project.Name,
                        ["version"] = x.Project.Version,
                        ["active"] = x.Project.Active,
                        ["affectedComponentUuids"] = new JsonArray(x.Comps.Select(c => (JsonNode)c.Uuid).ToArray()),
                    }).ToList();
                return Page(q, list);
            }

            case ["api", "v1", "finding", "project", var project]:
            {
                if (!Has("VIEW_VULNERABILITY"))
                {
                    return new Reply(403, null);
                }

                if (Data.Project(project) is null || !Sees(project))
                {
                    return Text(404, "The project could not be found.");
                }

                var suppressed = q["suppressed"] == "true";
                var search = q["searchText"].ToString();
                var rows = new List<JsonNode>();
                foreach (var c in Data.Components.Where(c => c.Project == project))
                {
                    foreach (var v in Data.VulnsOf(c))
                    {
                        Data.Analyses.TryGetValue(c.Uuid + "|" + v.Uuid, out var a);
                        if (a?.Suppressed == true && !suppressed)
                        {
                            continue;
                        }

                        if (search.Length > 0 && !v.VulnId.Contains(search, StringComparison.OrdinalIgnoreCase) && !v.Aliases.Any(x => x.Contains(search, StringComparison.OrdinalIgnoreCase))
                            && !c.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        rows.Add(new JsonObject
                        {
                            ["component"] = new JsonObject { ["uuid"] = c.Uuid, ["name"] = c.Name, ["group"] = c.Group, ["version"] = c.Version, ["purl"] = c.Purl, ["project"] = project },
                            ["vulnerability"] = VulnJson(v),
                            ["analysis"] = new JsonObject { ["state"] = a?.State ?? "NOT_SET", ["isSuppressed"] = a?.Suppressed ?? false, ["detail"] = a?.Details },
                            ["matrix"] = $"{project}:{c.Uuid}:{v.Uuid}",
                        });
                    }
                }

                var reply = Page(q, rows);
                return new Reply(reply.Status, reply.Body, reply.Total, Options.DeprecateFindings);
            }

            case ["api", "v1", "analysis"]:
            {
                if (!Has("VIEW_VULNERABILITY"))
                {
                    return new Reply(403, null);
                }

                var project = q["project"].ToString();
                if (project.Length > 0 && !Sees(project))
                {
                    return new Reply(403, null);
                }

                return Data.Analyses.TryGetValue(q["component"] + "|" + q["vulnerability"], out var a)
                    ? Ok(AnalysisJson(a))
                    : Text(404, "No analysis exists.");
            }

            case ["api", "v1", "violation", "project", var project]:
            {
                if (!Has("VIEW_POLICY_VIOLATION"))
                {
                    return new Reply(403, null);
                }

                if (Data.Project(project) is null || !Sees(project))
                {
                    return Text(404, "The project could not be found.");
                }

                var list = Data.Violations.Where(v => v.Project == project).Select(v => (JsonNode)new JsonObject
                {
                    ["uuid"] = v.Uuid,
                    ["type"] = v.Type,
                    ["timestamp"] = 1764576000000,
                    ["component"] = ComponentJson(Data.Components.First(c => c.Uuid == v.Component)),
                    ["policyCondition"] = new JsonObject
                    {
                        ["subject"] = v.Condition.Split(' ')[0],
                        ["operator"] = v.Condition.Split(' ').ElementAtOrDefault(1),
                        ["value"] = string.Join(' ', v.Condition.Split(' ').Skip(2)),
                        ["policy"] = new JsonObject { ["name"] = v.Policy, ["violationState"] = v.Level },
                    },
                }).ToList();
                return Page(q, list);
            }

            case ["api", "v2", "components"]:
            {
                if (!Has("VIEW_PORTFOLIO"))
                {
                    return new Reply(403, null);
                }

                var name = q["name_contains"].ToString();
                var group = q["group_contains"].ToString();
                var purl = q["purl_prefix"].ToString();
                var all = Data.Components.Where(c => Sees(c.Project)
                    && (name.Length == 0 || c.Name.Contains(name, StringComparison.OrdinalIgnoreCase))
                    && (group.Length == 0 || (c.Group ?? "").Contains(group, StringComparison.OrdinalIgnoreCase))
                    && (purl.Length == 0 || c.Purl.StartsWith(purl, StringComparison.Ordinal))).ToList();
                var limit = int.TryParse(q["limit"], out var l) ? Math.Clamp(l, 1, 1000) : 100;
                var start = int.TryParse(q["page_token"], out var s) ? s : 0;
                var page = all.Skip(start).Take(limit).Select(c =>
                {
                    var o = ComponentJson(c);
                    var p = Data.Project(c.Project)!;
                    o["project"] = new JsonObject { ["uuid"] = p.Uuid, ["name"] = p.Name, ["version"] = p.Version };
                    return (JsonNode)o;
                }).ToArray();
                return Ok(new JsonObject
                {
                    ["items"] = new JsonArray(page),
                    ["next_page_token"] = start + limit < all.Count ? (start + limit).ToString(CultureInfo.InvariantCulture) : null,
                    ["total"] = new JsonObject { ["count"] = all.Count, ["type"] = "EXACT" },
                });
            }

            default:
                return Text(404, "The resource could not be found.");
        }
    }

    private Reply PutAnalysis(string? body, KeyProfile key, Func<string, bool> sees)
    {
        JsonNode? b;
        try
        {
            b = JsonNode.Parse(body ?? "");
        }
        catch (JsonException)
        {
            return Text(400, "Invalid JSON.");
        }

        string? S(string k) => b?[k] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
        var project = S("project") ?? "";
        var component = S("component") ?? "";
        var vuln = S("vulnerability") ?? "";
        if (b?["suppressed"] is not null)
        {
            return Text(400, "Unrecognized field \"suppressed\".");
        }

        var c = Data.Components.FirstOrDefault(x => x.Uuid == component);
        var v = Data.Vulns.FirstOrDefault(x => x.Uuid == vuln);
        if (Data.Project(project) is null || c is null || v is null)
        {
            return Text(404, "The project, component or vulnerability could not be found.");
        }

        if (!sees(project))
        {
            return new Reply(403, null);
        }

        var a = Data.Analysis(component, vuln);
        void Change(string? newValue, string? old, string label, Action<string> set)
        {
            if (newValue is not null && newValue != (old ?? "NOT_SET"))
            {
                a.Comments.Add((++_clock, key.Name, $"{label}: {old ?? "NOT_SET"} → {newValue}"));
                set(newValue);
            }
        }

        Change(S("analysisState"), a.State, "Analysis", x => a.State = x);
        Change(S("analysisJustification"), a.Justification, "Justification", x => a.Justification = x == "NOT_SET" ? null : x);
        Change(S("analysisResponse"), a.Response, "Vendor Response", x => a.Response = x == "NOT_SET" ? null : x);
        if (S("analysisDetails") is { } details && details != a.Details)
        {
            a.Details = details;
            a.Comments.Add((++_clock, key.Name, "Details: " + details));
        }

        if (b?["isSuppressed"] is JsonValue sv && sv.GetValueKind() is JsonValueKind.True or JsonValueKind.False && sv.GetValue<bool>() != a.Suppressed)
        {
            a.Suppressed = sv.GetValue<bool>();
            a.Comments.Add((++_clock, key.Name, a.Suppressed ? "Suppressed" : "Unsuppressed"));
        }

        if (S("comment") is { Length: > 0 } comment)
        {
            a.Comments.Add((++_clock, key.Name, comment));
        }

        _writes.Enqueue(new SimWrite(project, component, v.VulnId, S("analysisState"), S("comment"), key.Name));
        return Ok(AnalysisJson(a));
    }

    private Reply Page(IQueryCollection q, List<JsonNode> all)
    {
        var size = int.TryParse(q["pageSize"], out var s) ? Math.Min(s, Options.MaxPageSize) : 100;
        var number = int.TryParse(q["pageNumber"], out var n) ? n : 1;
        var page = all.Skip((number - 1) * size).Take(size).Select(x => x.DeepClone()).ToArray();
        return new Reply(200, new JsonArray(page), all.Count);
    }

    private JsonObject ProjectJson(SimProject p, Func<string, bool> sees)
    {
        var o = new JsonObject
        {
            ["uuid"] = p.Uuid,
            ["name"] = p.Name,
            ["version"] = p.Version,
            ["active"] = p.Active,
            ["isLatest"] = p.IsLatest,
            ["lastBomImport"] = p.LastBomImport,
            ["tags"] = new JsonArray((p.Tags ?? []).Select(t => (JsonNode)new JsonObject { ["name"] = t }).ToArray()),
        };
        if (p.Parent is not null && Data.Project(p.Parent) is { } parent)
        {
            // The real server names the parent even when the key cannot see it.
            o["parent"] = new JsonObject { ["uuid"] = parent.Uuid, ["name"] = parent.Name, ["version"] = parent.Version };
        }

        o["hasChildren"] = Data.Projects.Any(c => c.Parent == p.Uuid);
        var counts = Data.Components.Where(c => c.Project == p.Uuid).SelectMany(Data.VulnsOf).GroupBy(v => v.Severity).ToDictionary(g => g.Key, g => g.Count());
        o["metrics"] = new JsonObject
        {
            ["critical"] = counts.GetValueOrDefault("CRITICAL"),
            ["high"] = counts.GetValueOrDefault("HIGH"),
            ["medium"] = counts.GetValueOrDefault("MEDIUM"),
            ["low"] = counts.GetValueOrDefault("LOW"),
            ["unassigned"] = counts.GetValueOrDefault("UNASSIGNED"),
        };
        _ = sees;
        return o;
    }

    private static JsonObject ComponentJson(SimComponent c) => new()
    {
        ["uuid"] = c.Uuid,
        ["group"] = c.Group,
        ["name"] = c.Name,
        ["version"] = c.Version,
        ["purl"] = c.Purl,
    };

    private static JsonObject VulnJson(SimVuln v)
    {
        var aliases = new JsonArray();
        foreach (var a in v.Aliases)
        {
            var main = v.Source == "NVD" ? "cveId" : "ghsaId";
            var other = a.StartsWith("CVE-", StringComparison.OrdinalIgnoreCase) ? "cveId" : a.StartsWith("GHSA-", StringComparison.OrdinalIgnoreCase) ? "ghsaId" : "osvId";
            aliases.Add(new JsonObject { [main] = v.VulnId, [other] = a });
        }

        return new JsonObject
        {
            ["uuid"] = v.Uuid,
            ["source"] = v.Source,
            ["vulnId"] = v.VulnId,
            ["title"] = v.Title,
            ["description"] = "Placeholder description of " + v.VulnId + ".",
            ["severity"] = v.Severity,
            ["cvssV3BaseScore"] = v.Cvss,
            ["epssScore"] = v.Epss,
            ["epssPercentile"] = Math.Min(1, v.Epss + 0.02),
            ["cwes"] = new JsonArray(new JsonObject { ["cweId"] = 20, ["name"] = "Improper Input Validation" }),
            ["aliases"] = aliases,
            ["published"] = "2021-12-10T00:00:00Z",
        };
    }

    private static JsonObject AnalysisJson(SimAnalysis a) => new()
    {
        ["analysisState"] = a.State,
        ["analysisJustification"] = a.Justification ?? "NOT_SET",
        ["analysisResponse"] = a.Response ?? "NOT_SET",
        ["analysisDetails"] = a.Details,
        ["isSuppressed"] = a.Suppressed,
        ["analysisComments"] = new JsonArray(a.Comments.Select(c => (JsonNode)new JsonObject { ["timestamp"] = c.Time, ["commenter"] = c.Commenter, ["comment"] = c.Text }).ToArray()),
    };
}
