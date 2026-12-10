using DTrackMcp.Core;
using DTrackMcp.Core.Audit;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.Ipc;
using DTrackMcp.Core.Permissions;
using DTrackMcp.Core.Tools;

namespace DTrackMcp.Tests;

public sealed class PermissionTests
{
    private static ToolDefinition Tool(string name) => ToolCatalog.Find(name)!;

    /// <summary>XPR 3.2 → XPR → Balances, leaf first.</summary>
    private static readonly string[] Xpr32Chain = [FakeDTrack.Xpr32, FakeDTrack.Xpr, FakeDTrack.Balances];

    private static Connection Conn(params string[] rights) => new()
    {
        Id = "c1",
        Name = "PROD",
        Url = Fake.Url,
        Rights = new KeyRights(rights.Length == 0 ? FakeDTrack.AllRights : rights, DateTimeOffset.UnixEpoch),
    };

    private static ProjectScope Scope(params string[] chain) => new(chain[0], "Balances / XPR / XPR 3.2", chain);

    [Fact]
    public void Defaults_read_allowed_write_blocked_and_system_always_allowed()
    {
        var s = new PermissionSettings();
        foreach (var g in new[] { ToolGroup.Search, ToolGroup.Findings, ToolGroup.Policies, ToolGroup.TriageRead })
        {
            Assert.Equal(PermissionMode.Allowed, PermissionSettings.DefaultFor(g));
        }

        Assert.Equal(PermissionMode.Blocked, PermissionSettings.DefaultFor(ToolGroup.TriageWrite));
        s.Groups[ToolGroup.System] = PermissionMode.Blocked;
        Assert.Equal(PermissionMode.Allowed, PermissionEvaluator.Evaluate(Tool("ping"), null, null, s).Mode);
    }

    [Fact]
    public void Deepest_level_wins_along_the_product_tree()
    {
        var c = Conn();
        var s = new PermissionSettings();
        var tool = Tool("dtrack_get_findings");
        s.Groups[ToolGroup.Findings] = PermissionMode.Ask;
        Assert.Equal(ModeSource.Group, PermissionEvaluator.Resolve(s, tool, c.Id, Xpr32Chain).Source);
        s.Tools[tool.Name] = PermissionMode.Allowed;
        Assert.Equal((PermissionMode.Allowed, ModeSource.Tool), Short(PermissionEvaluator.Resolve(s, tool, c.Id, Xpr32Chain)));
        s.ForConnection(c.Id).Groups[ToolGroup.Findings] = PermissionMode.Blocked;
        Assert.Equal((PermissionMode.Blocked, ModeSource.ConnectionGroup), Short(PermissionEvaluator.Resolve(s, tool, c.Id, Xpr32Chain)));
        s.ForProject(c.Id, FakeDTrack.Balances).Groups[ToolGroup.Findings] = PermissionMode.Ask;
        Assert.Equal((PermissionMode.Ask, ModeSource.NodeGroup), Short(PermissionEvaluator.Resolve(s, tool, c.Id, Xpr32Chain)));
        s.ForProject(c.Id, FakeDTrack.Xpr).Groups[ToolGroup.Findings] = PermissionMode.Allowed;
        var r = PermissionEvaluator.Resolve(s, tool, c.Id, Xpr32Chain);
        Assert.Equal((PermissionMode.Allowed, ModeSource.NodeGroup, FakeDTrack.Xpr), r);
        s.ForProject(c.Id, FakeDTrack.Xpr32).Tools[tool.Name] = PermissionMode.Blocked;
        Assert.Equal((PermissionMode.Blocked, ModeSource.ProjectTool), Short(PermissionEvaluator.Resolve(s, tool, c.Id, Xpr32Chain)));

        // XSR sits beside XPR: only the Balances setting applies there.
        Assert.Equal(PermissionMode.Ask, PermissionEvaluator.Resolve(s, tool, c.Id, [FakeDTrack.Xsr10, FakeDTrack.Xsr, FakeDTrack.Balances]).Mode);
    }

    [Fact]
    public void Per_tool_beats_per_group_on_the_same_level()
    {
        var c = Conn();
        var s = new PermissionSettings();
        s.ForProject(c.Id, FakeDTrack.Xpr).Groups[ToolGroup.TriageWrite] = PermissionMode.Allowed;
        s.ForProject(c.Id, FakeDTrack.Xpr).Tools["dtrack_copy_analysis"] = PermissionMode.Ask;
        Assert.Equal(PermissionMode.Allowed, PermissionEvaluator.Resolve(s, Tool("dtrack_set_analysis"), c.Id, Xpr32Chain).Mode);
        Assert.Equal(PermissionMode.Ask, PermissionEvaluator.Resolve(s, Tool("dtrack_copy_analysis"), c.Id, Xpr32Chain).Mode);
    }

    [Fact]
    public void Project_keys_ignore_uuid_case()
    {
        var s = new PermissionSettings();
        s.ForProject("c1", FakeDTrack.Xpr.ToUpperInvariant()).Groups[ToolGroup.Findings] = PermissionMode.Blocked;
        Assert.Equal(PermissionMode.Blocked, PermissionEvaluator.Resolve(s, Tool("dtrack_get_findings"), "c1", Xpr32Chain).Mode);
    }

    [Fact]
    public void Hidden_parent_refuses_every_tool_below_it()
    {
        var c = Conn();
        c.HiddenProjects = [FakeDTrack.Xpr];
        var d = PermissionEvaluator.Evaluate(Tool("dtrack_get_findings"), c, Scope(Xpr32Chain), new PermissionSettings());
        Assert.Equal(PermissionMode.Blocked, d.Mode);
        Assert.Equal(PermissionBlockKind.NotVisible, d.Kind);
        Assert.Contains("not visible", d.Reason);
    }

    [Fact]
    public void Missing_right_blocks_even_when_the_mode_allows()
    {
        var c = Conn("VIEW_PORTFOLIO", "VIEW_VULNERABILITY");
        var s = new PermissionSettings();
        s.ForProject(c.Id, FakeDTrack.Xpr).Groups[ToolGroup.TriageWrite] = PermissionMode.Allowed;
        var write = PermissionEvaluator.Evaluate(Tool("dtrack_set_analysis"), c, Scope(Xpr32Chain), s);
        Assert.Equal(PermissionBlockKind.NoRight, write.Kind);
        Assert.Contains("VULNERABILITY_ANALYSIS_UPDATE", write.Reason);
        Assert.Equal(PermissionBlockKind.NoRight, PermissionEvaluator.Evaluate(Tool("dtrack_get_policy_violations"), c, Scope(Xpr32Chain), s).Kind);
        Assert.Equal(PermissionMode.Allowed, PermissionEvaluator.Evaluate(Tool("dtrack_get_findings"), c, Scope(Xpr32Chain), s).Mode);
    }

    [Fact]
    public void Coarse_analysis_right_counts_for_writing()
    {
        var c = Conn("VIEW_PORTFOLIO", "VIEW_VULNERABILITY", "VULNERABILITY_ANALYSIS");
        Assert.Equal(RightValue.Yes, c.Rights!.Value(DtPermissions.VulnerabilityAnalysisUpdate));
        Assert.True(c.Rights.WritesWithCoarseRight);
    }

    [Fact]
    public async Task Tool_blocked_globally_is_not_listed_and_not_sent_to_dependency_track()
    {
        using var h = new Harness();
        h.Permissions.Update(s => s.Tools["dtrack_get_findings"] = PermissionMode.Blocked);
        Assert.DoesNotContain(h.Executor.VisibleTools(), t => t.Name == "dtrack_get_findings");

        var text = await h.Error("dtrack_get_findings", new { project = "XPR 3.2" });
        Assert.StartsWith("Tool blocked", text);
        Assert.Empty(h.DT.Calls);
        Assert.Equal(AuditOutcome.Blocked, h.Records().Single().Outcome);
    }

    [Fact]
    public void Tool_blocked_for_a_node_names_it_in_its_description()
    {
        using var h = new Harness();
        h.Permissions.Update(s =>
        {
            var m = s.ForProject(h.Connection.Id, FakeDTrack.Pipettes);
            m.Groups[ToolGroup.Findings] = PermissionMode.Blocked;
            m.Label = "Pipettes";
        });
        var tool = h.Executor.VisibleTools().Single(t => t.Name == "dtrack_get_findings");
        Assert.EndsWith("Not available for: Pipettes.", tool.Description);
    }

    [Fact]
    public async Task Node_override_keeps_a_globally_blocked_group_usable_below_it()
    {
        using var h = new Harness();
        h.Permissions.Update(s =>
        {
            s.Groups[ToolGroup.Findings] = PermissionMode.Blocked;
            s.ForProject(h.Connection.Id, FakeDTrack.Xpr).Groups[ToolGroup.Findings] = PermissionMode.Allowed;
        });
        Assert.Contains(h.Executor.VisibleTools(), t => t.Name == "dtrack_get_findings");
        await h.Ok("dtrack_get_findings", new { project = "XPR 3.2" });
        Assert.Equal("Blocked for Pipettes / Rainin 2.0.", await h.Error("dtrack_get_findings", new { project = "Rainin 2.0" }));
    }

    [Fact]
    public async Task Ask_without_manager_is_denied_at_once()
    {
        using var h = new Harness();
        h.Permissions.Update(s => s.Groups[ToolGroup.Findings] = PermissionMode.Ask);
        var text = await h.Error("dtrack_get_findings", new { project = "XPR 3.2" });
        Assert.StartsWith(ToolExecutor.NoManagerText, text);
        Assert.DoesNotContain(h.DT.Calls, c => c.StartsWith("findings", StringComparison.Ordinal));
        var records = h.Records();
        Assert.Equal(AuditOutcome.Pending, records[0].Outcome);
        Assert.Equal("waiting for approval", records[0].Result);
        Assert.Equal(AuditOutcome.Denied, records[1].Outcome);
    }

    [Fact]
    public async Task Ask_approved_runs_and_the_request_names_the_path()
    {
        var manager = new FakeManager(ApprovalOutcome.Approved);
        using var h = new Harness(manager: manager);
        h.SetMode(FakeDTrack.Xpr, ToolGroup.Findings, PermissionMode.Ask);
        await h.Ok("dtrack_get_findings", new { project = "XPR 3.2" });
        var request = Assert.Single(manager.Requests);
        Assert.Equal("Claude Code wants to run dtrack_get_findings in Balances / XPR / XPR 3.2", request.Title);
        Assert.Equal("PROD", request.Connection);
        Assert.Equal(Xpr32Chain, request.Chain);
    }

    [Fact]
    public async Task Ask_denied_says_so()
    {
        using var h = new Harness(manager: new FakeManager(ApprovalOutcome.Denied));
        h.Permissions.Update(s => s.Tools["dtrack_get_findings"] = PermissionMode.Ask);
        Assert.Equal("Denied by the user.", await h.Error("dtrack_get_findings", new { project = "XPR 3.2" }));
    }

    [Fact]
    public async Task Paused_server_refuses_calls()
    {
        var manager = new FakeManager(ApprovalOutcome.Approved) { IsPaused = true };
        using var h = new Harness(manager: manager);
        Assert.StartsWith("Paused by the user", await h.Error("dtrack_get_hierarchy"));
    }

    private static (PermissionMode, ModeSource) Short((PermissionMode Mode, ModeSource Source, string? SetOn) r) => (r.Mode, r.Source);
}
