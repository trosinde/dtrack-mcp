using System.Text.Json.Nodes;
using DTrackSimulator;
using static DTrackMcp.IntegrationTests.SimulatorEndToEndTests;

namespace DTrackMcp.IntegrationTests;

/// <summary>
/// The write tools end to end: the real dtrack-mcp process over stdio against the simulator's
/// PUT /api/v1/analysis – default Blocked, dry run, preview execution, attribution comment, copy with
/// per-target results, overwrite protection, missing rights and the approval without Manager.
/// </summary>
public sealed class SimulatorWriteTests
{
    private const string Cve = SimData.Log4j44832;

    /// <summary>Simulator + dtrack-mcp; “connection test” applies the tree, then Triage write is set per project like in the Manager.</summary>
    private static Task<(Simulator Sim, McpProcess Mcp)> StartWritableAsync(string apiKey = SimulatorOptions.TeamKey, string mode = "allowed", params string[] writable) =>
        StartAsync(apiKey: apiKey, beforeStart: async mcp =>
        {
            await mcp.TestConnectionAsync("SIM");
            foreach (var project in writable.Length > 0 ? writable : ["Atlas / Alpha"])
            {
                await mcp.SetTriageWriteAsync("SIM", project, mode);
            }
        });

    private static JsonObject Finding(string project, string vulnerability, string? stamp = null) =>
        Args(("project", project), ("vulnerability", vulnerability), ("stamp", stamp));

    private static async Task<string> StampAsync(McpProcess mcp, string project, string vulnerability)
    {
        var r = await mcp.CallAsync("dtrack_get_analysis", Args(("project", project), ("vulnerability", vulnerability)));
        Assert.False(r.IsError, r.Text);
        return Str(Items(r, "analyses").Single(), "stamp")!;
    }

    private static string Component(string project, string name) => SimData.Sample().Component(project, name)!.Uuid;

    [Fact]
    public async Task Write_tools_are_blocked_by_default()
    {
        var (sim, mcp) = await StartAsync();
        await using var _ = sim;
        await using var __ = mcp;

        Assert.Equal(ReadTools, await mcp.ListToolsAsync());
        var r = await mcp.CallAsync("dtrack_set_analysis", Args(("findings", new JsonArray(Finding("Alpha 3.2", Cve))), ("state", "EXPLOITABLE")));
        Assert.True(r.IsError);
        Assert.Contains("Writing is off", r.Text);
        Assert.Empty(sim.Writes);
        Assert.DoesNotContain(sim.Requests, q => q.Method != "GET");
    }

    [Fact]
    public async Task Key_without_analysis_right_gets_no_write_tools()
    {
        var (sim, mcp) = await StartWritableAsync(SimulatorOptions.ReadOnlyKey);
        await using var _ = sim;
        await using var __ = mcp;

        Assert.Equal(ReadTools, await mcp.ListToolsAsync());
        var r = await mcp.CallAsync("dtrack_set_analysis", Args(("findings", new JsonArray(Finding("Alpha 3.2", Cve))), ("state", "EXPLOITABLE")));
        Assert.True(r.IsError);
        Assert.Contains("VULNERABILITY_ANALYSIS_UPDATE", r.Text);
        Assert.Empty(sim.Writes);
    }

    [Fact]
    public async Task Set_analysis_dry_run_then_execute_preview()
    {
        var (sim, mcp) = await StartWritableAsync();
        await using var _ = sim;
        await using var __ = mcp;

        Assert.Equal([.. ReadTools, "dtrack_set_analysis", "dtrack_copy_analysis"], await mcp.ListToolsAsync());
        var stamp = await StampAsync(mcp, "Atlas / Alpha / Alpha 3.2", Cve);
        sim.ClearRequests();

        var dry = await mcp.CallAsync("dtrack_set_analysis", Args(
            ("findings", new JsonArray(Finding("Atlas / Alpha / Alpha 3.2", Cve, stamp))),
            ("state", "EXPLOITABLE"), ("response", "UPDATE"), ("comment", "Upgrade to 2.17.2 planned."), ("dryRun", true)));
        Assert.False(dry.IsError, dry.Text);
        Assert.StartsWith("Preview p-", dry.Summary);
        Assert.Contains("nothing changed", dry.Summary);
        var previewId = Str(dry.Body, "previewId")!;
        Assert.Equal("Allowed", Str(dry.Body, "mode"));
        Assert.Contains("IN_TRIAGE → EXPLOITABLE", Str(Items(dry, "changes").Single(), "change"));
        Assert.Empty(sim.Writes);
        Assert.DoesNotContain(sim.Requests, q => q.Method != "GET");

        var run = await mcp.CallAsync("dtrack_set_analysis", Args(("previewId", previewId)));
        Assert.False(run.IsError, run.Text);
        Assert.Contains("1 done, 0 skipped, 0 failed", run.Summary);
        var write = Assert.Single(sim.Writes);
        Assert.Equal(SimData.Alpha32, write.Project);
        Assert.Equal(Cve, write.Vulnerability);
        Assert.Equal("EXPLOITABLE", write.State);
        Assert.Equal("Security Team", write.KeyName);
        Assert.StartsWith("Upgrade to 2.17.2 planned.", write.Comment);
        Assert.Contains("(DTrack MCP)", write.Comment);
        Assert.Contains("via Claude Code (DTrack MCP)", write.Comment);
        Assert.Single(sim.Requests, q => q.Method == "PUT" && q.Path == "/api/v1/analysis");

        var after = await mcp.CallAsync("dtrack_get_analysis", Args(("project", "Alpha 3.2"), ("vulnerability", Cve)));
        var a = Items(after, "analyses").Single();
        Assert.Equal("EXPLOITABLE", Str(a, "state"));
        Assert.Equal("UPDATE", Str(a, "response"));
        Assert.NotEqual(stamp, Str(a, "stamp"));

        // A preview runs once.
        var again = await mcp.CallAsync("dtrack_set_analysis", Args(("previewId", previewId)));
        Assert.True(again.IsError);
        Assert.Contains("unknown or expired", again.Text);
        Assert.Single(sim.Writes);
    }

    [Fact]
    public async Task Set_analysis_checks_rules_and_blocked_projects()
    {
        var (sim, mcp) = await StartWritableAsync();
        await using var _ = sim;
        await using var __ = mcp;

        var noDetails = await mcp.CallAsync("dtrack_set_analysis", Args(("findings", new JsonArray(Finding("Alpha 3.2", Cve))), ("state", "NOT_AFFECTED")));
        Assert.True(noDetails.IsError);
        Assert.Contains("needs “details”", noDetails.Text);

        // Lab Secret is outside the node with Triage write.
        var blocked = await mcp.CallAsync("dtrack_set_analysis", Args(("findings", new JsonArray(Finding("Lab Secret 1.0", SimData.Log4Shell))), ("state", "EXPLOITABLE")));
        Assert.True(blocked.IsError, blocked.Text);
        Assert.Empty(sim.Writes);
        Assert.DoesNotContain(sim.Requests, q => q.Method == "PUT");
    }

    [Fact]
    public async Task Copy_analysis_to_a_node_reports_each_target()
    {
        var (sim, mcp) = await StartWritableAsync();
        await using var _ = sim;
        await using var __ = mcp;

        // Alpha 3.2 has log4j 2.17.1, the source 2.14.1: skipped unless the component change is allowed.
        var strict = await mcp.CallAsync("dtrack_copy_analysis", Args(("vulnerability", Cve), ("source", "Atlas / Alpha / Alpha 3.1"), ("node", "Atlas / Alpha")));
        Assert.False(strict.IsError, strict.Text);
        Assert.Equal("Nothing to change: 2 targets skipped.", strict.Summary);
        Assert.Equal(["Atlas / Alpha / Alpha 3.0:already assessed", "Atlas / Alpha / Alpha 3.2:component differs"],
            Items(strict, "skipped").Select(s => $"{Str(s, "path")}:{Str(s, "reason")}").Order());

        var dry = await mcp.CallAsync("dtrack_copy_analysis", Args(("vulnerability", Cve), ("source", "Atlas / Alpha / Alpha 3.1"), ("node", "Atlas / Alpha"), ("allowComponentChange", true)));
        Assert.False(dry.IsError, dry.Text);
        Assert.StartsWith("Preview p-", dry.Summary);
        Assert.Contains("(1 finding, 1 skipped)", dry.Summary);
        Assert.Equal("Atlas / Alpha / Alpha 3.2", Str(Items(dry, "changes").Single(), "path"));
        var skipped = Items(dry, "skipped").Single();
        Assert.Equal("Atlas / Alpha / Alpha 3.0", Str(skipped, "path"));
        Assert.Equal("already assessed", Str(skipped, "reason"));
        Assert.Equal("EXPLOITABLE", Str(skipped, "state"));
        Assert.Empty(sim.Writes);

        var run = await mcp.CallAsync("dtrack_copy_analysis", Args(("previewId", Str(dry.Body, "previewId"))));
        Assert.False(run.IsError, run.Text);
        Assert.Contains("1 done, 1 skipped, 0 failed", run.Summary);
        Assert.Equal("Atlas / Alpha / Alpha 3.2", Str(Items(run, "done").Single(), "path"));
        Assert.Equal("already assessed", Str(Items(run, "skipped").Single(), "reason"));

        var write = Assert.Single(sim.Writes);
        Assert.Equal(SimData.Alpha32, write.Project);
        Assert.Equal("NOT_AFFECTED", write.State);
        Assert.StartsWith("Copied from Alpha 3.1 via MCP", write.Comment);
        Assert.Contains("(DTrack MCP)", write.Comment);

        var a = sim.Data.Analysis(Component(SimData.Alpha32, "log4j-core"), sim.Data.Vuln(Cve)!.Uuid);
        Assert.Equal("NOT_AFFECTED", a.State);
        Assert.Equal("CODE_NOT_REACHABLE", a.Justification);
        Assert.Equal("JDBC appender is not configured.", a.Details);
        Assert.Equal("EXPLOITABLE", sim.Data.Analysis(Component(SimData.Alpha30, "log4j-core"), sim.Data.Vuln(Cve)!.Uuid).State);
    }

    [Fact]
    public async Task Finding_changed_between_dry_run_and_execute_is_skipped()
    {
        var (sim, mcp) = await StartWritableAsync();
        await using var _ = sim;
        await using var __ = mcp;

        var dry = await mcp.CallAsync("dtrack_set_analysis", Args(
            ("findings", new JsonArray(Finding("Alpha 3.2", Cve), Finding("Alpha 3.2", SimData.Jackson))),
            ("state", "EXPLOITABLE")));
        Assert.False(dry.IsError, dry.Text);
        Assert.Contains("(2 findings, 0 skipped)", dry.Summary);

        // Someone edits the log4j analysis in Dependency-Track meanwhile.
        sim.Touch(Component(SimData.Alpha32, "log4j-core"), Cve);

        var run = await mcp.CallAsync("dtrack_set_analysis", Args(("previewId", Str(dry.Body, "previewId"))));
        Assert.False(run.IsError, run.Text);
        Assert.Contains("1 done, 1 skipped, 0 failed", run.Summary);
        var skipped = Items(run, "skipped").Single();
        Assert.Equal(Cve, Str(skipped, "vulnerability"));
        Assert.Equal("changed since read", Str(skipped, "reason"));
        Assert.Equal(SimData.Jackson, Assert.Single(sim.Writes).Vulnerability);
        Assert.Equal("IN_TRIAGE", sim.Data.Analysis(Component(SimData.Alpha32, "log4j-core"), sim.Data.Vuln(Cve)!.Uuid).State);
    }

    [Fact]
    public async Task Stale_stamp_is_skipped_in_the_dry_run()
    {
        var (sim, mcp) = await StartWritableAsync();
        await using var _ = sim;
        await using var __ = mcp;

        var stamp = await StampAsync(mcp, "Alpha 3.2", Cve);
        sim.Touch(Component(SimData.Alpha32, "log4j-core"), Cve);

        var r = await mcp.CallAsync("dtrack_set_analysis", Args(("findings", new JsonArray(Finding("Alpha 3.2", Cve, stamp))), ("state", "EXPLOITABLE"), ("dryRun", true)));
        Assert.False(r.IsError, r.Text);
        Assert.Equal("Nothing to change: 1 target skipped.", r.Summary);
        Assert.Equal("changed since read", Str(Items(r, "skipped").Single(), "reason"));
        Assert.Empty(sim.Writes);
    }

    [Fact]
    public async Task Stale_stamp_without_dry_run_reports_the_skip()
    {
        var (sim, mcp) = await StartWritableAsync();
        await using var _ = sim;
        await using var __ = mcp;

        var stamp = await StampAsync(mcp, "Alpha 3.2", Cve);
        sim.Touch(Component(SimData.Alpha32, "log4j-core"), Cve);

        var r = await mcp.CallAsync("dtrack_set_analysis", Args(("findings", new JsonArray(Finding("Alpha 3.2", Cve, stamp))), ("state", "EXPLOITABLE")));
        Assert.False(r.IsError, r.Text);
        Assert.Contains("changed since read", r.Text);
        Assert.Empty(sim.Writes);
    }

    [Fact]
    public async Task Ask_without_manager_is_refused()
    {
        var (sim, mcp) = await StartWritableAsync(mode: "ask", writable: "Atlas / Beta");
        await using var _ = sim;
        await using var __ = mcp;

        var r = await mcp.CallAsync("dtrack_set_analysis", Args(("findings", new JsonArray(Finding("Beta 1.0", SimData.LodashGhsa))), ("state", "EXPLOITABLE")));
        Assert.True(r.IsError);
        Assert.Contains("DTrack MCP Manager not running", r.Text);
        Assert.Empty(sim.Writes);
    }
}
