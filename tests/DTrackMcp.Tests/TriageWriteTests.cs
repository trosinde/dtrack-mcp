using DTrackMcp.Core;
using DTrackMcp.Core.Ipc;
using DTrackMcp.Core.Permissions;

namespace DTrackMcp.Tests;

public sealed class TriageWriteTests
{
    private static Harness Writable(FakeManager? manager = null, PermissionMode mode = PermissionMode.Allowed, Action<Core.Connections.Connection>? configure = null, Core.Connections.ServerSettings? settings = null)
    {
        var h = new Harness(manager: manager, configure: configure, settings: settings);
        h.SetMode(FakeDTrack.Alpha, ToolGroup.TriageWrite, mode);
        return h;
    }

    private static object NotAffected(string project, bool? dryRun = null, string? stamp = null) => new
    {
        findings = new[] { new { project, vulnerability = FakeDTrack.Log4j44832, component = "log4j-core", stamp } },
        state = "NOT_AFFECTED",
        justification = "CODE_NOT_REACHABLE",
        details = "JDBC appender is not configured.",
        dryRun,
    };

    [Fact]
    public async Task Blocked_by_default()
    {
        using var h = new Harness();
        Assert.Contains("Triage write", await h.Error("dtrack_set_analysis", NotAffected("Alpha 3.2")));
        Assert.Empty(h.DT.Writes);
    }

    [Fact]
    public async Task Single_finding_writes_with_attribution_comment()
    {
        using var h = Writable();
        var (summary, body) = await h.Ok("dtrack_set_analysis", NotAffected("Alpha 3.2"));
        Assert.Contains("1 done, 0 skipped, 0 failed", summary);
        Assert.Matches("^j-[0-9a-f]{8}$", body["jobId"]!.GetValue<string>());
        var w = Assert.Single(h.DT.Writes);
        Assert.Equal(FakeDTrack.Alpha32, w.ProjectUuid);
        Assert.Equal("NOT_AFFECTED", w.State);
        Assert.Equal("CODE_NOT_REACHABLE", w.Justification);
        Assert.Contains("(DTrack MCP)", w.Comment);
        Assert.Contains("Claude Code", w.Comment);
        Assert.Equal("NOT_AFFECTED", h.DT.AnalysisOf(FakeDTrack.Alpha32, "log4j-core", FakeDTrack.Log4j44832).State);

        var raw = string.Join("\n", Directory.GetFiles(h.Paths.LogsDirectory).Select(File.ReadAllText));
        Assert.DoesNotContain("JDBC appender", raw);
    }

    [Fact]
    public async Task Audit_comment_can_be_switched_off()
    {
        using var h = Writable(configure: c => c.AuditComment = false);
        await h.Ok("dtrack_set_analysis", NotAffected("Alpha 3.2"));
        Assert.DoesNotContain("(DTrack MCP)", Assert.Single(h.DT.Writes).Comment ?? "");
    }

    [Fact]
    public async Task Dry_run_then_preview_id_executes_once()
    {
        using var h = Writable();
        var (summary, body) = await h.Ok("dtrack_set_analysis", NotAffected("Alpha 3.2", dryRun: true));
        Assert.StartsWith("Preview p-", summary);
        Assert.Empty(h.DT.Writes);
        var id = body["previewId"]!.GetValue<string>();

        var (done, _) = await h.Ok("dtrack_set_analysis", new { previewId = id });
        Assert.Contains("1 done", done);
        Assert.Single(h.DT.Writes);
        await h.Error("dtrack_set_analysis", new { previewId = id });
        Assert.Single(h.DT.Writes);
    }

    [Fact]
    public async Task Changed_since_read_is_skipped()
    {
        using var h = Writable();
        var (_, analysis) = await h.Ok("dtrack_get_analysis", new { project = "Alpha 3.2", vulnerability = FakeDTrack.Log4j44832 });
        var stamp = analysis.ToJsonString().Split("\"stamp\":\"")[1][..12];
        h.DT.Touch(FakeDTrack.Alpha32, "log4j-core", FakeDTrack.Log4j44832);

        var (summary, body) = await h.Ok("dtrack_set_analysis", NotAffected("Alpha 3.2", stamp: stamp));
        Assert.Empty(h.DT.Writes);
        Assert.Equal("Nothing to change: 1 target skipped.", summary);
        Assert.Contains("changed since read", body.ToJsonString());
    }

    [Theory]
    [InlineData("EXPLOITABLE", "CODE_NOT_REACHABLE", "details")]
    [InlineData("FALSE_POSITIVE", null, null)]
    public async Task Rules_refuse_inconsistent_assessments(string state, string? justification, string? details)
    {
        using var h = Writable();
        await h.Error("dtrack_set_analysis", new
        {
            findings = new[] { new { project = "Alpha 3.2", vulnerability = FakeDTrack.Log4j44832, component = "log4j-core" } },
            state,
            justification,
            details,
        });
        Assert.Empty(h.DT.Writes);
    }

    [Fact]
    public async Task Missing_write_right_blocks()
    {
        var dt = FakeDTrack.Sample();
        dt.Permissions = ["VIEW_PORTFOLIO", "VIEW_VULNERABILITY"];
        using var h = new Harness(dt);
        h.SetMode(FakeDTrack.Alpha, ToolGroup.TriageWrite, PermissionMode.Allowed);
        Assert.Contains("VULNERABILITY_ANALYSIS_UPDATE", await h.Error("dtrack_set_analysis", NotAffected("Alpha 3.2")));
        Assert.Empty(h.DT.Writes);
    }

    [Fact]
    public async Task Copy_to_a_node_writes_open_targets_and_skips_assessed()
    {
        using var h = Writable();
        // Alpha 3.2 has log4j-core 2.17.1, the source 2.14.1: copied only with allowComponentChange.
        var (none, skippedOnly) = await h.Ok("dtrack_copy_analysis", new { vulnerability = FakeDTrack.Log4j44832, source = "Alpha 3.1", component = "log4j-core", node = "Atlas / Alpha" });
        Assert.Equal("Nothing to change: 2 targets skipped.", none);
        Assert.Contains("component differs", skippedOnly["skipped"]!.ToJsonString());

        var args = new { vulnerability = FakeDTrack.Log4j44832, source = "Alpha 3.1", component = "log4j-core", node = "Atlas / Alpha", allowComponentChange = true };
        var (preview, body) = await h.Ok("dtrack_copy_analysis", args);
        Assert.StartsWith("Preview p-", preview);
        Assert.Contains("already assessed", body["skipped"]!.ToJsonString());
        Assert.Contains("Alpha 3.0", body["skipped"]!.ToJsonString());
        Assert.Contains("Alpha 3.2", body["changes"]!.ToJsonString());

        var (summary, _) = await h.Ok("dtrack_copy_analysis", new { previewId = body["previewId"]!.GetValue<string>() });
        Assert.Contains("1 done", summary);
        var w = Assert.Single(h.DT.Writes);
        Assert.Equal(FakeDTrack.Alpha32, w.ProjectUuid);
        Assert.Equal("NOT_AFFECTED", w.State);
        Assert.Contains("Copied from", w.Comment);
        Assert.Equal("EXPLOITABLE", h.DT.AnalysisOf(FakeDTrack.Alpha30, "log4j-core", FakeDTrack.Log4j44832).State);
    }

    [Fact]
    public async Task Copy_with_overwrite_replaces_assessed_targets()
    {
        using var h = Writable();
        var (_, body) = await h.Ok("dtrack_copy_analysis", new { vulnerability = FakeDTrack.Log4j44832, source = "Alpha 3.1", component = "log4j-core", node = "Atlas / Alpha", overwrite = true, allowComponentChange = true });
        await h.Ok("dtrack_copy_analysis", new { previewId = body["previewId"]!.GetValue<string>() });
        Assert.Equal(2, h.DT.Writes.Count);
    }

    [Fact]
    public async Task Ask_sends_an_approval_with_targets_and_skipped_ones()
    {
        var manager = new FakeManager(ApprovalOutcome.Approved);
        using var h = Writable(manager, PermissionMode.Ask);
        var (_, body) = await h.Ok("dtrack_copy_analysis", new { vulnerability = FakeDTrack.Log4j44832, source = "Alpha 3.1", component = "log4j-core", node = "Atlas / Alpha", allowComponentChange = true });
        await h.Ok("dtrack_copy_analysis", new { previewId = body["previewId"]!.GetValue<string>() });

        var request = Assert.Single(manager.Requests);
        var write = request.Write!;
        Assert.Equal(1, write.Count);
        Assert.Equal(1, write.Skipped);
        Assert.Equal("NOT_AFFECTED", write.State);
        Assert.Contains(write.First, f => f.SkipReason == "already assessed");
        Assert.Contains("Alpha 3.1", write.Source);
        Assert.Single(h.DT.Writes);
    }

    [Fact]
    public async Task Ask_denied_writes_nothing()
    {
        using var h = Writable(new FakeManager(ApprovalOutcome.Denied), PermissionMode.Ask);
        await h.Error("dtrack_set_analysis", NotAffected("Alpha 3.2"));
        Assert.Empty(h.DT.Writes);
    }

    [Fact]
    public async Task Job_limit_is_enforced()
    {
        using var h = Writable(settings: new Core.Connections.ServerSettings { MaxWriteFindings = 1 });
        var text = await h.Error("dtrack_copy_analysis", new { vulnerability = FakeDTrack.Log4j44832, source = "Alpha 3.1", component = "log4j-core", node = "Atlas / Alpha", overwrite = true, allowComponentChange = true });
        Assert.Contains("1", text);
        Assert.Empty(h.DT.Writes);
    }
}
