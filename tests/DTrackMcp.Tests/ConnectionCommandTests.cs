using DTrackMcp.Core.Connections;
using DTrackMcp.Server;

namespace DTrackMcp.Tests;

public sealed class ConnectionCommandTests : IDisposable
{
    private readonly TempDir _dir = new();

    private async Task<(int Code, string Out, string Err)> Run(ConnectionStore store, string input, FakeHttp? http, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await ConnectionCommand.RunAsync(["connection", .. args], store, new ServerSettings(), new StringReader(input), output, error,
            http is null ? null : () => http, ct: TestContext.Current.CancellationToken, permissions: new DTrackMcp.Core.Permissions.PermissionStore(_dir.AppPaths));
        return (code, output.ToString(), error.ToString());
    }

    /// <summary>Version, team key with all rights and the sample tree (Alpha under Atlas, Lab Secret on its own).</summary>
    internal static FakeHttp SampleServer() => new FakeHttp()
        .On("api/version", "{\"application\":\"Dependency-Track\",\"version\":\"5.2.3\"}")
        .On("api/v1/user/self/permissions", "", System.Net.HttpStatusCode.Unauthorized)
        .On("api/v1/team/self", "{\"name\":\"Security Team\",\"permissions\":[{\"name\":\"VIEW_PORTFOLIO\"},{\"name\":\"VIEW_VULNERABILITY\"},{\"name\":\"VIEW_POLICY_VIOLATION\"},{\"name\":\"VULNERABILITY_ANALYSIS_UPDATE\"}]}")
        .On("api/v1/project", $$$"""
            [
              {"uuid":"{{{FakeDTrack.Atlas}}}","name":"Atlas","active":true},
              {"uuid":"{{{FakeDTrack.Alpha}}}","name":"Alpha","active":true,"parent":{"uuid":"{{{FakeDTrack.Atlas}}}"}},
              {"uuid":"{{{FakeDTrack.Alpha31}}}","name":"Alpha","version":"3.1","active":true,"parent":{"uuid":"{{{FakeDTrack.Alpha}}}"}},
              {"uuid":"{{{FakeDTrack.Alpha32}}}","name":"Alpha","version":"3.2","active":true,"parent":{"uuid":"{{{FakeDTrack.Alpha}}}"}},
              {"uuid":"{{{FakeDTrack.Secret}}}","name":"Lab Secret","version":"1.0","active":true}
            ]
            """, headers: new Dictionary<string, string> { ["X-Total-Count"] = "5" });

    [Fact]
    public async Task Add_test_list_hide_write_remove()
    {
        var store = new ConnectionStore(_dir.AppPaths, new FakeProtector());
        var (code, _, _) = await Run(store, Fake.ApiKey + "\n", null, "add", "PROD", Fake.Url);
        Assert.Equal(0, code);
        Assert.True(store.Find("PROD")!.IsDefault);

        if (!OperatingSystem.IsWindows())
        {
            store.SetApiKey(store.Find("PROD")!, Fake.ApiKey);
        }

        var http = SampleServer();
        (code, var output, var err) = await Run(store, "", http, "test", "PROD");
        Assert.True(code == 0, err);
        Assert.Contains("PROD: Dependency-Track 5.2.3", output);
        Assert.Contains("API key: team Security Team", output);
        Assert.Contains("VULNERABILITY_ANALYSIS_UPDATE", output);
        Assert.Contains("Projects visible: 5 (3 leaves)", output);
        Assert.DoesNotContain(Fake.ApiKey, output);
        Assert.All(http.Requests, r => Assert.Equal(Fake.ApiKey, r.ApiKey ?? Fake.ApiKey));
        var prod = store.Find("PROD")!;
        Assert.Equal("5.2.3", prod.Detected!.Version);
        Assert.Equal(RightValue.Yes, prod.Rights!.Value(DtPermissions.VulnerabilityAnalysisUpdate));
        Assert.NotNull(new Core.Hierarchy.HierarchyStore(_dir.AppPaths).Load(prod.Id));

        (_, output, _) = await Run(store, "", null, "list");
        Assert.Contains("PROD (default)", output);
        Assert.Contains("API key stored", output);

        await Run(store, "", null, "hide", "PROD", "Atlas / Alpha");
        Assert.Equal([FakeDTrack.Alpha], store.Find("PROD")!.HiddenProjects);
        await Run(store, "", null, "unhide", "PROD", FakeDTrack.Alpha.ToUpperInvariant());
        Assert.Empty(store.Find("PROD")!.HiddenProjects);

        (code, output, _) = await Run(store, "", null, "write", "PROD", "Alpha", "ask");
        Assert.Equal(0, code);
        Assert.Contains("Triage write on Atlas / Alpha (PROD) is Ask", output);
        var modes = new DTrackMcp.Core.Permissions.PermissionStore(_dir.AppPaths).Get();
        var alpha = modes.Projects[DTrackMcp.Core.Permissions.PermissionSettings.ProjectKey(prod.Id, FakeDTrack.Alpha)];
        Assert.Equal(DTrackMcp.Core.Permissions.PermissionMode.Ask, alpha.Groups[DTrackMcp.Core.ToolGroup.TriageWrite]);
        Assert.Equal("Atlas / Alpha", alpha.Label);
        (code, _, err) = await Run(store, "", null, "write", "PROD", "Nope 9", "ask");
        Assert.Equal(1, code);
        Assert.Contains("No project “Nope 9”", err);
        (code, _, _) = await Run(store, "", null, "write", "PROD", "Alpha", "maybe");
        Assert.Equal(2, code);

        (code, _, _) = await Run(store, "", null, "remove", "PROD");
        Assert.Equal(0, code);
        Assert.Empty(store.GetAll());
        Assert.Null(new Core.Hierarchy.HierarchyStore(_dir.AppPaths).Load(prod.Id));
    }

    [Fact]
    public async Task Test_of_a_4x_server_is_refused()
    {
        var store = new ConnectionStore(_dir.AppPaths, new FakeProtector());
        store.Save(new Connection { Name = "OLD", Url = Fake.Url }, null);
        store.SetApiKey(store.Find("OLD")!, Fake.ApiKey);
        var http = new FakeHttp().On("api/version", "{\"application\":\"Dependency-Track\",\"version\":\"4.12.7\"}");
        var (code, _, err) = await Run(store, "", http, "test", "OLD");
        Assert.Equal(1, code);
        Assert.Contains("4.12.7", err);
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task Unknown_verb_prints_usage()
    {
        var store = new ConnectionStore(_dir.AppPaths, new FakeProtector());
        var (code, _, err) = await Run(store, "", null, "frobnicate");
        Assert.Equal(2, code);
        Assert.Contains("dtrack-mcp connection add", err);
    }

    public void Dispose() => _dir.Dispose();
}
