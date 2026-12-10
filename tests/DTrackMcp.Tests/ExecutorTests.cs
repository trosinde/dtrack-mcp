using DTrackMcp.Core.Audit;
using DTrackMcp.Core.DTrack;

namespace DTrackMcp.Tests;

public sealed class ExecutorTests
{
    [Fact]
    public async Task No_connection_configured_says_what_to_do()
    {
        using var dir = new TempDir();
        var store = new Core.Connections.ConnectionStore(dir.AppPaths, new FakeProtector());
        var executor = new Core.Tools.ToolExecutor(store, new FakeSessionFactory(FakeDTrack.Sample(), new(), dir.AppPaths), new AuditLog(dir.AppPaths));
        var r = await executor.ExecuteAsync("dtrack_get_hierarchy", null, "Claude Code", TestContext.Current.CancellationToken);
        Assert.True(r.IsError);
        Assert.Contains("No Dependency-Track connection configured", r.Text);
    }

    [Fact]
    public async Task Unknown_connection_lists_configured_ones()
    {
        using var h = new Harness();
        Assert.Equal("Unknown connection “TEST”. Configured: PROD.", await h.Error("dtrack_get_hierarchy", new { connection = "TEST" }));
    }

    [Fact]
    public async Task Missing_key_names_the_connection()
    {
        using var h = new Harness(withKey: false);
        var text = await h.Error("dtrack_get_hierarchy");
        Assert.Contains("PROD", text);
        Assert.Contains("set-key", text);
        Assert.Empty(h.DT.Calls);
    }

    [Fact]
    public async Task Rejected_key_is_marked_and_never_echoed()
    {
        var dt = FakeDTrack.Sample();
        using var h = new Harness(dt, client: new ThrowingDTrack(dt, new DTrackApiException(DTrackErrorKind.Unauthorized, $"Key {Fake.ApiKey} rejected (401)")));
        var text = await h.Error("dtrack_get_hierarchy");
        Assert.DoesNotContain(Fake.ApiKey, text);
        Assert.NotNull(h.Store.Find("PROD")!.LastAuthFailure);
        var raw = string.Join("\n", Directory.GetFiles(h.Paths.LogsDirectory).Select(File.ReadAllText));
        Assert.DoesNotContain(Fake.ApiKey, raw);
    }

    [Fact]
    public async Task Audit_record_has_metadata_only()
    {
        using var h = new Harness();
        await h.Ok("dtrack_get_analysis", new { project = "Alpha 3.1", vulnerability = FakeDTrack.Log4j44832 });
        var r = h.Records().Single();
        Assert.Equal("Claude Code", r.Client);
        Assert.Equal("PROD", r.Connection);
        Assert.Contains("Alpha 3.1", r.Project);
        Assert.Equal(AuditOutcome.Ok, r.Outcome);
        var raw = string.Join("\n", Directory.GetFiles(h.Paths.LogsDirectory).Select(File.ReadAllText));
        Assert.DoesNotContain("JDBC appender is not configured", raw);
        Assert.DoesNotContain(Fake.ApiKey, raw);
    }

    [Fact]
    public async Task System_tools_work_without_dependency_track()
    {
        using var h = new Harness();
        var (summary, body) = await h.Ok("dtrack_list_connections");
        Assert.Equal("1 connection: PROD", summary);
        Assert.Equal("5.2.3", body["connections"]![0]!["version"]!.GetValue<string>());
        Assert.Contains("VULNERABILITY_ANALYSIS_UPDATE", body["connections"]![0]!["permissions"]!.AsArray().Select(p => p!.GetValue<string>()));
        var (pong, _) = await h.Ok("ping");
        Assert.Equal("pong", pong);
        Assert.Empty(h.DT.Calls);
    }

    [Fact]
    public void Tool_list_names_connections_and_hides_write_tools_by_default()
    {
        using var h = new Harness();
        var tools = h.Executor.VisibleTools();
        var findings = tools.Single(t => t.Name == "dtrack_get_findings");
        Assert.Equal("PROD", findings.InputSchema["properties"]!["connection"]!["enum"]![0]!.GetValue<string>());
        Assert.Contains("PROD (default)", h.Executor.Instructions());
        Assert.DoesNotContain(tools, t => t.Name is "dtrack_set_analysis" or "dtrack_copy_analysis");
        Assert.Equal(12, tools.Count);
    }

    [Fact]
    public void Write_tools_are_listed_once_triage_write_is_set_somewhere()
    {
        using var h = new Harness();
        h.SetMode(FakeDTrack.Alpha, Core.ToolGroup.TriageWrite, Core.Permissions.PermissionMode.Ask);
        Assert.Contains(h.Executor.VisibleTools(), t => t.Name == "dtrack_copy_analysis");
    }

    [Fact]
    public async Task Unsupported_version_is_refused_with_the_reason()
    {
        using var h = new Harness(client: new ThrowingDTrack(FakeDTrack.Sample(), new DTrackApiException(DTrackErrorKind.UnsupportedVersion, "PROD: Dependency-Track 4.12.7 is not supported – DTrack MCP needs 5.0 or later.")));
        Assert.Contains("needs 5.0", await h.Error("dtrack_get_hierarchy"));
    }

    /// <summary>Fails every read with the given exception.</summary>
    private sealed class ThrowingDTrack(FakeDTrack inner, Exception ex) : IDTrackClient
    {
        public ServerCapabilities Capabilities => inner.Capabilities;

        public Task<IReadOnlyList<DtProject>> ListProjectsAsync(CancellationToken ct) => throw ex;

        public Task<DtVulnerability?> GetVulnerabilityAsync(string source, string vulnId, CancellationToken ct) => throw ex;

        public Task<IReadOnlyList<DtAffectedProject>> AffectedProjectsAsync(string source, string vulnId, bool excludeInactive, CancellationToken ct) => throw ex;

        public Task<IReadOnlyList<DtFinding>> FindingsAsync(string projectUuid, bool includeSuppressed, string? searchText, CancellationToken ct) => throw ex;

        public Task<IReadOnlyList<DtComponentHit>> FindComponentsAsync(string? name, string? group, string? purlPrefix, CancellationToken ct) => throw ex;

        public Task<DtAnalysis> GetAnalysisAsync(string projectUuid, string componentUuid, string vulnerabilityUuid, CancellationToken ct) => throw ex;

        public Task<IReadOnlyList<DtViolation>> ViolationsAsync(string projectUuid, bool includeSuppressed, CancellationToken ct) => throw ex;

        public Task<KeyIdentity> KeyIdentityAsync(CancellationToken ct) => throw ex;
    }
}
