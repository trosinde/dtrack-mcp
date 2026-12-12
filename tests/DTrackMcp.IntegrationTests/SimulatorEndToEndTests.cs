using System.Text.Json.Nodes;
using DTrackSimulator;

namespace DTrackMcp.IntegrationTests;

/// <summary>
/// The read tools end to end: the real dtrack-mcp process over stdio, as Claude Code calls it, against
/// the Dependency-Track simulator in the variants the server has to handle (keys, versions, paging,
/// deprecation, faults).
/// </summary>
public sealed class SimulatorEndToEndTests
{
    internal static readonly string[] ReadTools =
    [
        "dtrack_list_connections", "ping", "dtrack_get_vulnerability", "dtrack_find_affected", "dtrack_find_component",
        "dtrack_get_hierarchy", "dtrack_get_project_versions", "dtrack_get_findings", "dtrack_diff_findings",
        "dtrack_get_policy_violations", "dtrack_get_analysis", "dtrack_find_related_analyses",
    ];

    /// <summary>Starts the simulator and dtrack-mcp with one default connection “SIM”.</summary>
    internal static async Task<(Simulator Sim, McpProcess Mcp)> StartAsync(SimulatorOptions? options = null, string apiKey = SimulatorOptions.TeamKey,
        JsonObject? settings = null, Func<McpProcess, Task>? beforeStart = null)
    {
        var sim = await Simulator.StartAsync(options, ct: TestContext.Current.CancellationToken);
        var mcp = new McpProcess();
        if (settings is not null)
        {
            mcp.WriteSettings(settings);
        }

        await mcp.AddConnectionAsync("SIM", sim.BaseUrl, apiKey, isDefault: true);
        if (beforeStart is not null)
        {
            await beforeStart(mcp);
        }

        await mcp.StartAsync();
        return (sim, mcp);
    }

    internal static JsonObject Args(params (string Name, JsonNode? Value)[] values)
    {
        var o = new JsonObject();
        foreach (var (n, v) in values)
        {
            o[n] = v;
        }

        return o;
    }

    internal static JsonArray Arr(params string[] values) => new(values.Select(v => (JsonNode)v).ToArray());

    internal static IEnumerable<JsonNode> Items(ToolResult r, string name) => r.Body?[name]?.AsArray().Select(x => x!) ?? [];

    internal static string? Str(JsonNode? n, string name) => n?[name]?.GetValue<string>();

    private static void AssertOk(ToolResult r) => Assert.False(r.IsError, r.Text);

    [Fact]
    public async Task Cli_test_detects_version_rights_and_tree()
    {
        await using var sim = await Simulator.StartAsync(ct: TestContext.Current.CancellationToken);
        await using var mcp = new McpProcess();
        await mcp.AddConnectionAsync("SIM", sim.BaseUrl, SimulatorOptions.TeamKey);

        var (exit, output, error) = await mcp.RunCliAsync(["connection", "test", "SIM"]);
        Assert.True(exit == 0, error);
        Assert.Contains("SIM: Dependency-Track 5.2.3", output);
        Assert.Contains("API key: team Security Team", output);
        Assert.Contains("VULNERABILITY_ANALYSIS_UPDATE", output);
        Assert.Contains("Projects visible: 10 (6 leaves)", output);
        Assert.True(File.Exists(Path.Combine(mcp.DataRoot, "hierarchy", JsonNode.Parse(File.ReadAllText(Path.Combine(mcp.DataRoot, "connections.json")))!["connections"]![0]!["id"]!.GetValue<string>() + ".json")),
            "connection test applies the product tree (hierarchy/<id>.json)");

        (exit, output, _) = await mcp.RunCliAsync(["connection", "list"]);
        Assert.Equal(0, exit);
        Assert.Contains("SIM (default)", output);
        Assert.Contains("Dependency-Track 5.2.3", output);
        Assert.DoesNotContain(SimulatorOptions.TeamKey, output + error);
        Assert.DoesNotContain(SimulatorOptions.TeamKey, File.ReadAllText(Path.Combine(mcp.DataRoot, "connections.json")));
    }

    [Fact]
    public async Task Cli_test_with_portfolio_access_control_counts_invisible_parents()
    {
        await using var sim = await Simulator.StartAsync(ct: TestContext.Current.CancellationToken);
        await using var mcp = new McpProcess();
        await mcp.AddConnectionAsync("SIM", sim.BaseUrl, SimulatorOptions.PacKey);

        var (exit, output, error) = await mcp.RunCliAsync(["connection", "test", "SIM"]);
        Assert.True(exit == 0, error);
        Assert.Contains("API key: service account", output);
        Assert.Contains("Projects visible: 5 (4 leaves, 2 parents not visible)", output);
        Assert.DoesNotContain(SimulatorOptions.PacKey, output + error);
    }

    [Fact]
    public async Task Tools_list_offers_read_tools_and_hides_blocked_write_tools()
    {
        var (sim, mcp) = await StartAsync();
        await using var _ = sim;
        await using var __ = mcp;

        // Triage write is Blocked by default and therefore not offered at all.
        Assert.Equal(ReadTools, await mcp.ListToolsAsync());

        var ping = await mcp.CallAsync("ping");
        AssertOk(ping);
        Assert.Equal("pong", ping.Summary);

        var connections = await mcp.CallAsync("dtrack_list_connections");
        AssertOk(connections);
        Assert.Equal("1 connection: SIM", connections.Summary);
        var c = Items(connections, "connections").Single();
        Assert.Equal("ok", Str(c, "apiKey"));
        Assert.DoesNotContain(SimulatorOptions.TeamKey, connections.Text);
    }

    [Fact]
    public async Task Edited_permissions_refresh_the_tool_list_of_a_connected_client()
    {
        var (sim, mcp) = await StartAsync(beforeStart: m => m.TestConnectionAsync("SIM"));
        await using var _ = sim;
        await using var __ = mcp;
        Assert.DoesNotContain("dtrack_set_analysis", await mcp.ListToolsAsync());

        // The CLI writes permissions.json while the client is connected.
        await mcp.SetTriageWriteAsync("SIM", "Atlas / Alpha", "allowed");

        await mcp.WaitForNotificationAsync("notifications/tools/list_changed");
        Assert.Contains("dtrack_set_analysis", await mcp.ListToolsAsync());
    }

    [Fact]
    public async Task Server_start_deletes_log_files_older_than_30_days()
    {
        await using var mcp = new McpProcess();
        var logs = Directory.CreateDirectory(Path.Join(mcp.DataRoot, "logs")).FullName;
        string LogFile(int daysAgo) => Path.Join(logs, $"audit-{DateTime.Now.AddDays(-daysAgo):yyyyMMdd}.jsonl");
        var (old, recent) = (LogFile(32), LogFile(28));
        await File.WriteAllTextAsync(old, "{}\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(recent, "{}\n", TestContext.Current.CancellationToken);

        await mcp.StartAsync();

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
    }

    [Fact]
    public async Task All_read_tools_against_the_sample_portfolio_send_only_GET()
    {
        var (sim, mcp) = await StartAsync();
        await using var _ = sim;
        await using var __ = mcp;
        sim.ClearRequests();

        var vuln = await mcp.CallAsync("dtrack_get_vulnerability", Args(("id", "CVE-2021-44228")));
        AssertOk(vuln);
        Assert.StartsWith("CVE-2021-44228 (NVD): CRITICAL – Log4Shell", vuln.Summary);
        Assert.Contains("GHSA-jfh8-c2jp-5v3q (GITHUB)", Items(vuln, "aliases").Select(a => a.GetValue<string>()));

        var component = await mcp.CallAsync("dtrack_find_component", Args(("name", "log4j-core"), ("version", "2.14.1")));
        AssertOk(component);
        // Alpha 3.0 is inactive (activeOnly default true).
        Assert.Equal(["Atlas / Alpha / Alpha 3.1", "Lab Secret 1.0"], Items(component, "hits").Select(h => Str(h, "path")));

        var versions = await mcp.CallAsync("dtrack_get_project_versions", Args(("project", "Alpha")));
        AssertOk(versions);
        Assert.Equal("Alpha: 3 versions (2 active), newest first.", versions.Summary);
        Assert.Equal(["3.2", "3.1", "3.0"], Items(versions, "versions").Select(v => Str(v, "version")));

        var hierarchy = await mcp.CallAsync("dtrack_get_hierarchy");
        AssertOk(hierarchy);
        Assert.Equal("6 leaves under 3 roots on SIM.", hierarchy.Summary);
        Assert.DoesNotContain("placeholder", hierarchy.Text);

        var findings = await mcp.CallAsync("dtrack_get_findings", Args(("project", "Atlas / Alpha / Alpha 3.2")));
        AssertOk(findings);
        Assert.Equal("Atlas / Alpha / Alpha 3.2: 2 findings (1 high, 1 medium).", findings.Summary);
        Assert.Equal(["CVE-2022-42003", "CVE-2021-44832"], Items(findings, "findings").Select(f => Str(f, "vulnerability")));

        var open = await mcp.CallAsync("dtrack_get_findings", Args(("project", "Atlas / Alpha"), ("state", Arr("open"))));
        AssertOk(open);
        Assert.StartsWith("Atlas / Alpha (3 leaves): 4 findings", open.Summary);
        Assert.All(Items(open, "findings"), f => Assert.Contains(Str(f, "state"), new[] { "NOT_SET", "IN_TRIAGE" }));

        var violations = await mcp.CallAsync("dtrack_get_policy_violations", Args(("project", "Atlas / Alpha")));
        AssertOk(violations);
        Assert.Equal("Atlas / Alpha (3 leaves): 2 violations (1 FAIL, 1 WARN).", violations.Summary);
        var fail = Items(violations, "violations").First();
        Assert.Equal("No critical vulnerabilities", Str(fail, "policy"));
        Assert.Equal("SECURITY", Str(fail, "type"));
        Assert.Equal("Atlas / Alpha / Alpha 3.1", Str(fail, "path"));

        var onlyLicense = await mcp.CallAsync("dtrack_get_policy_violations", Args(("project", "Alpha 3.2"), ("type", Arr("LICENSE"))));
        AssertOk(onlyLicense);
        Assert.Equal("Atlas / Alpha / Alpha 3.2: 1 violation (1 WARN).", onlyLicense.Summary);

        var analysis = await mcp.CallAsync("dtrack_get_analysis", Args(("project", "Atlas / Alpha / Alpha 3.1"), ("vulnerability", "CVE-2021-44832")));
        AssertOk(analysis);
        Assert.Equal("Atlas / Alpha / Alpha 3.1: CVE-2021-44832 in org.apache.logging.log4j:log4j-core@2.14.1 – NOT_AFFECTED.", analysis.Summary);
        var a = Items(analysis, "analyses").Single();
        Assert.Equal("CODE_NOT_REACHABLE", Str(a, "justification"));
        Assert.Equal("JDBC appender is not configured.", Str(a, "details"));
        Assert.Equal("Max Muster", Str(a["comments"]![0], "by"));
        Assert.Matches("^[0-9a-f]{12}$", Str(a, "stamp"));

        var related = await mcp.CallAsync("dtrack_find_related_analyses", Args(("vulnerability", "CVE-2021-44832"), ("project", "Alpha")));
        AssertOk(related);
        Assert.Equal("CVE-2021-44832 in Alpha: present in 3 of 3 versions, 2 assessed.", related.Summary);
        Assert.Equal(["3.2:IN_TRIAGE", "3.1:NOT_AFFECTED", "3.0:EXPLOITABLE"], Items(related, "versions").Select(v => $"{Str(v, "version")}:{Str(v, "state")}"));

        var requests = sim.Requests;
        Assert.NotEmpty(requests);
        Assert.All(requests, r => Assert.Equal("GET", r.Method));
        Assert.Empty(sim.Writes);
    }

    [Fact]
    public async Task Find_affected_searches_aliases()
    {
        var (sim, mcp) = await StartAsync();
        await using var _ = sim;
        await using var __ = mcp;
        sim.ClearRequests();

        var r = await mcp.CallAsync("dtrack_find_affected", Args(("id", "CVE-2021-44228")));
        AssertOk(r);
        Assert.Equal("CVE-2021-44228: 3 projects in 3 products, 3 findings, 3 not assessed (searched: CVE-2021-44228, GHSA-jfh8-c2jp-5v3q).", r.Summary);
        var hits = Items(r, "hits").ToList();
        Assert.Equal(["Atlas / Alpha / Alpha 3.1", "Lab Secret 1.0", "Nova / Gamma 2.0"], hits.Select(h => Str(h, "path")));
        Assert.Equal(["CVE-2021-44228", "CVE-2021-44228", "GHSA-jfh8-c2jp-5v3q"], hits.Select(h => Str(h, "foundAs")));
        Assert.Equal("org.apache.logging.log4j:log4j-core@2.14.0", Str(hits[2], "component"));
        Assert.Contains(sim.Requests, q => q.Path == "/api/v1/vulnerability/source/GITHUB/vuln/GHSA-jfh8-c2jp-5v3q/projects");

        // Asked under the GHSA, the CVE findings are found through the alias.
        var byGhsa = await mcp.CallAsync("dtrack_find_affected", Args(("id", "GHSA-jfh8-c2jp-5v3q")));
        AssertOk(byGhsa);
        Assert.Equal(["Atlas / Alpha / Alpha 3.1", "Lab Secret 1.0", "Nova / Gamma 2.0"], Items(byGhsa, "hits").Select(h => Str(h, "path")));

        // Without aliases only the CVE itself; inactive projects on request.
        var noAlias = await mcp.CallAsync("dtrack_find_affected", Args(("id", "CVE-2021-44228"), ("includeAliases", false), ("activeOnly", false)));
        AssertOk(noAlias);
        Assert.Equal(["Atlas / Alpha / Alpha 3.0", "Atlas / Alpha / Alpha 3.1", "Lab Secret 1.0"], Items(noAlias, "hits").Select(h => Str(h, "path")));
        Assert.False(Items(noAlias, "hits").First()["active"]!.GetValue<bool>());

        var unknown = await mcp.CallAsync("dtrack_find_affected", Args(("id", "CVE-2099-0001")));
        AssertOk(unknown);
        Assert.StartsWith("No project the API key can see contains CVE-2099-0001", unknown.Summary);
    }

    [Fact]
    public async Task Hierarchy_with_portfolio_access_control_shows_placeholders()
    {
        var (sim, mcp) = await StartAsync(apiKey: SimulatorOptions.PacKey);
        await using var _ = sim;
        await using var __ = mcp;

        var r = await mcp.CallAsync("dtrack_get_hierarchy");
        AssertOk(r);
        Assert.Equal("4 leaves under 2 roots on SIM.", r.Summary);
        var roots = Items(r, "tree").ToList();
        Assert.Equal(["Atlas", "Nova"], roots.Select(n => Str(n, "name")));
        Assert.All(roots, n =>
        {
            Assert.True(n["placeholder"]!.GetValue<bool>());
            Assert.Null(n["uuid"]);
        });
        Assert.Contains(Items(r, "notes"), n => n.GetValue<string>().Contains("placeholder", StringComparison.Ordinal));
        Assert.DoesNotContain("Lab Secret", r.Text);

        var alpha = roots[0]["children"]!.AsArray().Single()!;
        Assert.Equal("Alpha", Str(alpha, "name"));
        Assert.Equal(SimData.Alpha, Str(alpha, "uuid"));
        Assert.Equal(["Alpha 3.2", "Alpha 3.1", "Alpha 3.0"], alpha["children"]!.AsArray().Select(l => Str(l, "name")));

        // Findings work through the placeholder path.
        var findings = await mcp.CallAsync("dtrack_get_findings", Args(("project", "Nova / Gamma 2.0")));
        AssertOk(findings);
        Assert.StartsWith("Nova / Gamma 2.0: 2 findings", findings.Summary);

        var secret = await mcp.CallAsync("dtrack_get_findings", Args(("project", "Lab Secret 1.0")));
        Assert.True(secret.IsError);
        Assert.Contains("No project “Lab Secret 1.0”", secret.Text);
    }

    [Fact]
    public async Task Findings_page_through_capped_server_pages_and_tool_pages()
    {
        // The server caps v1 pages at 1 item: every list needs several pageNumber requests.
        var (sim, mcp) = await StartAsync(new SimulatorOptions { MaxPageSize = 1 }, settings: new JsonObject { ["findingsPageSize"] = 4 });
        await using var _ = sim;
        await using var __ = mcp;
        sim.ClearRequests();

        var page1 = await mcp.CallAsync("dtrack_get_findings", Args(("project", "Atlas / Alpha")));
        AssertOk(page1);
        Assert.Equal("Atlas / Alpha (3 leaves): 6 findings (2 critical, 1 high, 3 medium), page 1 of 2.", page1.Summary);
        Assert.Equal(4, Items(page1, "findings").Count());
        Assert.Equal(6, page1.Body!["total"]!.GetValue<int>());
        Assert.Equal(2, page1.Body!["nextPage"]!.GetValue<int>());

        var finding31 = sim.Requests.Where(q => q.Path == "/api/v1/finding/project/" + SimData.Alpha31).Select(q => q.Query).ToList();
        Assert.Equal(["?pageNumber=1&pageSize=100", "?pageNumber=2&pageSize=100"], finding31);
        var projectPages = sim.Requests.Where(q => q.Path == "/api/v1/project").Select(q => q.Query).Distinct().ToList();
        Assert.Equal(Enumerable.Range(1, 10).Select(n => $"?pageNumber={n}&pageSize=100"), projectPages);

        var page2 = await mcp.CallAsync("dtrack_get_findings", Args(("project", "Atlas / Alpha"), ("page", 2)));
        AssertOk(page2);
        Assert.Equal(2, Items(page2, "findings").Count());
        Assert.Null(page2.Body!["nextPage"]);
        var keys = Items(page1, "findings").Concat(Items(page2, "findings")).Select(f => Str(f, "key") + Str(f, "path")).ToList();
        Assert.Equal(6, keys.Distinct().Count());

        var page3 = await mcp.CallAsync("dtrack_get_findings", Args(("project", "Atlas / Alpha"), ("page", 3)));
        Assert.True(page3.IsError);
        Assert.Contains("Page 3 does not exist", page3.Text);
    }

    [Fact]
    public async Task Project_list_is_paged_to_the_end()
    {
        var (sim, mcp) = await StartAsync(new SimulatorOptions { BulkProjects = 250 });
        await using var _ = sim;
        await using var __ = mcp;
        sim.ClearRequests();

        var r = await mcp.CallAsync("dtrack_get_hierarchy", Args(("node", "Bulk"), ("depth", 1)));
        AssertOk(r);
        Assert.Equal("250 leaves under 1 root on SIM.", r.Summary);
        Assert.Equal(
            ["?pageNumber=1&pageSize=100", "?pageNumber=2&pageSize=100", "?pageNumber=3&pageSize=100"],
            sim.Requests.Where(q => q.Path == "/api/v1/project").Select(q => q.Query));
    }

    [Fact]
    public async Task Diff_findings_between_releases()
    {
        var (sim, mcp) = await StartAsync();
        await using var _ = sim;
        await using var __ = mcp;

        var r = await mcp.CallAsync("dtrack_diff_findings", Args(("from", "Alpha 3.1"), ("to", "Alpha 3.2")));
        AssertOk(r);
        Assert.Equal("Atlas / Alpha / Alpha 3.1 → Atlas / Alpha / Alpha 3.2: 1 new, 1 gone, 1 unchanged (1 with a different analysis).", r.Summary);
        Assert.Equal("CVE-2022-42003", Str(Items(r, "new").Single(), "vulnerability"));
        Assert.Equal("CVE-2021-44228", Str(Items(r, "gone").Single(), "vulnerability"));
        var same = Items(r, "unchanged").Single();
        Assert.Equal("CVE-2021-44832", Str(same, "vulnerability"));
        Assert.Equal("org.apache.logging.log4j:log4j-core@2.14.1 → 2.17.1", Str(same, "component"));
        Assert.Equal("NOT_AFFECTED", Str(same, "stateFrom"));
        Assert.Equal("IN_TRIAGE", Str(same, "stateTo"));
        Assert.False(same["sameAnalysis"]!.GetValue<bool>());

        var node = await mcp.CallAsync("dtrack_diff_findings", Args(("from", "Atlas / Alpha"), ("to", "Alpha 3.2")));
        Assert.True(node.IsError);
        Assert.Contains("is a node, not a single release", node.Text);
    }

    [Fact]
    public async Task Expired_key_is_reported_without_the_key()
    {
        var (sim, mcp) = await StartAsync(apiKey: SimulatorOptions.ExpiredKey);
        await using var _ = sim;
        await using var __ = mcp;

        var r = await mcp.CallAsync("dtrack_find_affected", Args(("id", "CVE-2021-44228")));
        Assert.True(r.IsError);
        Assert.Contains("API key for connection SIM rejected (401)", r.Text);
        Assert.DoesNotContain(SimulatorOptions.ExpiredKey, r.Text);

        var connections = await mcp.CallAsync("dtrack_list_connections");
        AssertOk(connections);
        Assert.Equal("rejected (401)", Str(Items(connections, "connections").Single(), "apiKey"));

        var (exit, output, error) = await mcp.RunCliAsync(["connection", "test", "SIM"]);
        Assert.Equal(1, exit);
        Assert.Contains("401", error);
        Assert.DoesNotContain(SimulatorOptions.ExpiredKey, output + error + mcp.Stderr);
    }

    [Fact]
    public async Task Dependency_track_4_is_refused()
    {
        var (sim, mcp) = await StartAsync(new SimulatorOptions { Version = "4.12.7" });
        await using var _ = sim;
        await using var __ = mcp;
        sim.ClearRequests();

        var r = await mcp.CallAsync("dtrack_get_hierarchy");
        Assert.True(r.IsError);
        Assert.Contains("Dependency-Track 4.12.7 is not supported", r.Text);
        Assert.All(sim.Requests, q => Assert.Equal("/api/version", q.Path));

        var (exit, _, error) = await mcp.RunCliAsync(["connection", "test", "SIM"]);
        Assert.Equal(1, exit);
        Assert.Contains("4.12.7 is not supported", error);
    }

    [Fact]
    public async Task Deprecated_endpoint_warns_on_stderr_and_still_answers()
    {
        var (sim, mcp) = await StartAsync(new SimulatorOptions { DeprecateFindings = true });
        await using var _ = sim;
        await using var __ = mcp;

        var r = await mcp.CallAsync("dtrack_get_findings", Args(("project", "Alpha 3.1")));
        AssertOk(r);
        Assert.StartsWith("Atlas / Alpha / Alpha 3.1: 2 findings", r.Summary);
        Assert.True(await mcp.WaitForStderrAsync("Warning: Dependency-Track (SIM) reports api/v1/finding/project/" + SimData.Alpha31 + " as deprecated."), mcp.Stderr);
    }

    [Fact]
    public async Task Rate_limit_is_retried_once()
    {
        var (sim, mcp) = await StartAsync();
        await using var _ = sim;
        await using var __ = mcp;
        var path = "/api/v1/finding/project/" + SimData.Alpha31;

        sim.ClearRequests();
        sim.Faults.Enqueue(new Fault(FaultKind.TooManyRequests, path, Count: 1, RetryAfterSeconds: 1));
        var r = await mcp.CallAsync("dtrack_get_findings", Args(("project", "Alpha 3.1")));
        AssertOk(r);
        Assert.Equal([429, 200], sim.Requests.Where(q => q.Path == path).Select(q => q.Status));

        // A second 429 in a row is not retried again.
        sim.ClearRequests();
        sim.Faults.Enqueue(new Fault(FaultKind.TooManyRequests, path, Count: 2, RetryAfterSeconds: 1));
        var limited = await mcp.CallAsync("dtrack_get_findings", Args(("project", "Alpha 3.1")));
        Assert.True(limited.IsError);
        Assert.Contains("rate limiting (429)", limited.Text);
        Assert.Equal([429, 429], sim.Requests.Where(q => q.Path == path).Select(q => q.Status));
    }

    [Fact]
    public async Task Missing_view_policy_violation_right_is_reported()
    {
        var keys = new Dictionary<string, KeyProfile>(new SimulatorOptions().Keys)
        {
            [SimulatorOptions.ReadOnlyKey] = new("No policies", "team", ["VIEW_PORTFOLIO", "VIEW_VULNERABILITY"]),
        };
        var (sim, mcp) = await StartAsync(new SimulatorOptions { Keys = keys }, SimulatorOptions.ReadOnlyKey);
        await using var _ = sim;
        await using var __ = mcp;

        var r = await mcp.CallAsync("dtrack_get_policy_violations", Args(("project", "Alpha 3.1")));
        Assert.True(r.IsError);
        Assert.Contains("No permission (403)", r.Text);
        Assert.Contains("VIEW_POLICY_VIOLATION", r.Text);
    }
}
