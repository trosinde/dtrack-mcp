using System.Net;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.DTrack;

namespace DTrackMcp.Tests;

/// <summary>Requests and parsing of <see cref="DTrackClient"/> / <see cref="DTrackWriter"/> against canned HTTP answers.</summary>
public sealed class DTrackClientContractTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static (DTrackClient Client, DTrackHttp Http) Client(FakeHttp fake, string version = "5.2.3", int pageSize = 100)
    {
        var connection = new Connection { Name = "PROD", Url = Fake.Url };
        var http = new DTrackHttp(connection, Fake.ApiKey, new ServerSettings(), fake, (_, _) => Task.CompletedTask);
        return (new DTrackClient(http, ServerCapabilities.From(version), pageSize), http);
    }

    private static Dictionary<string, string> Total(int n) => new() { [DTrackHttp.TotalCountHeader] = n.ToString(System.Globalization.CultureInfo.InvariantCulture) };

    [Fact]
    public async Task Detection_reads_api_version_and_refuses_4x()
    {
        var fake = new FakeHttp().On("api/version", "{\"application\":\"Dependency-Track\",\"version\":\"5.2.3\"}");
        var (_, http) = Client(fake);
        Assert.Equal("5.2.3", await DTrackClient.DetectAsync(http, Ct));
        Assert.True(ServerCapabilities.From("5.2.3").IsSupported);
        Assert.True(ServerCapabilities.From("5.2.3").HasServiceAccounts);
        Assert.False(ServerCapabilities.From("5.1.0").HasServiceAccounts);
        Assert.False(ServerCapabilities.From("4.12.7").IsSupported);
        Assert.Contains("4.12.7 is not supported", ServerCapabilities.From("4.12.7").UnsupportedReason);
    }

    [Fact]
    public async Task Detection_rejects_a_frontend_url()
    {
        var fake = new FakeHttp().On("api/version", "{\"application\":\"Something else\",\"version\":\"1.0\"}");
        var ex = await Assert.ThrowsAsync<DTrackApiException>(() => DTrackClient.DetectAsync(Client(fake).Http, Ct));
        Assert.Contains("did not answer like Dependency-Track", ex.Message);
    }

    [Fact]
    public async Task Every_request_carries_the_api_key_header()
    {
        var fake = new FakeHttp().On("api/v1/project", "[]", headers: Total(0));
        await Client(fake).Client.ListProjectsAsync(Ct);
        var r = Assert.Single(fake.Requests);
        Assert.Equal(Fake.ApiKey, r.ApiKey);
        Assert.StartsWith(Fake.Url + "/api/v1/project?", r.Url);
    }

    [Fact]
    public async Task Paging_v1_continues_to_the_total_count()
    {
        var fake = new FakeHttp()
            .On("pageNumber=1", "[{\"uuid\":\"a\",\"name\":\"A\"},{\"uuid\":\"b\",\"name\":\"B\"}]", headers: Total(3))
            .On("pageNumber=2", "[{\"uuid\":\"c\",\"name\":\"C\"}]", headers: Total(3));
        var projects = await Client(fake, pageSize: 2).Client.ListProjectsAsync(Ct);
        Assert.Equal(["a", "b", "c"], projects.Select(p => p.Uuid));
        Assert.Equal(2, fake.Requests.Count);
        Assert.All(fake.Requests, r => Assert.Contains("pageSize=2", r.Url));
    }

    [Fact]
    public async Task Paging_v1_does_not_trust_a_capped_page_size()
    {
        // The server caps pages at 1 although 100 were asked for: the total count keeps the client going.
        var fake = new FakeHttp()
            .On("pageNumber=1", "[{\"uuid\":\"a\",\"name\":\"A\"}]", headers: Total(2))
            .On("pageNumber=2", "[{\"uuid\":\"b\",\"name\":\"B\"}]", headers: Total(2));
        Assert.Equal(2, (await Client(fake).Client.ListProjectsAsync(Ct)).Count);
    }

    [Fact]
    public async Task Paging_v2_follows_page_tokens()
    {
        var fake = new FakeHttp()
            .On("page_token=t2", "{\"items\":[{\"uuid\":\"c2\",\"name\":\"log4j-core\",\"version\":\"2.17.1\",\"project\":{\"uuid\":\"p2\",\"name\":\"Alpha\",\"version\":\"3.2\"}}],\"total\":2}")
            .On("api/v2/components", "{\"items\":[{\"uuid\":\"c1\",\"name\":\"log4j-core\",\"version\":\"2.14.1\",\"project\":{\"uuid\":\"p1\",\"name\":\"Alpha\",\"version\":\"3.1\"}}],\"next_page_token\":\"t2\",\"total\":2}");
        var hits = await Client(fake).Client.FindComponentsAsync("log4j-core", null, null, Ct);
        Assert.Equal(["p1", "p2"], hits.Select(h => h.ProjectUuid));
        Assert.Contains("name_contains=log4j-core", fake.Requests[0].Url);
    }

    [Fact]
    public async Task Deprecation_header_raises_an_event_per_answer()
    {
        var fake = new FakeHttp().On("api/v1/finding/project", "[]", headers: new Dictionary<string, string> { [DTrackHttp.DeprecatedHeader] = "true", [DTrackHttp.TotalCountHeader] = "0" });
        var (client, http) = Client(fake);
        var seen = new List<string>();
        http.Deprecated += seen.Add;
        await client.FindingsAsync("p1", false, null, Ct);
        await client.FindingsAsync("p1", false, null, Ct);
        Assert.Equal(["api/v1/finding/project/p1", "api/v1/finding/project/p1"], seen);

        // The session warns once per endpoint, whatever the project.
        Assert.Equal(DTrackSessionFactory.DeprecationKey($"api/v1/finding/project/{FakeDTrack.Alpha31}"), DTrackSessionFactory.DeprecationKey($"api/v1/finding/project/{FakeDTrack.Alpha32}"));
    }

    [Fact]
    public async Task Missing_analysis_is_none()
    {
        var fake = new FakeHttp().On("api/v1/analysis", "No analysis exists.", HttpStatusCode.NotFound);
        var a = await Client(fake).Client.GetAnalysisAsync("p", "c", "v", Ct);
        Assert.Equal("NOT_SET", a.State);
        Assert.Contains("project=p", fake.Requests[0].Url);
    }

    [Fact]
    public async Task Team_key_falls_back_to_team_self()
    {
        var fake = new FakeHttp()
            .On("api/v1/user/self/permissions", "", HttpStatusCode.Unauthorized)
            .On("api/v1/team/self", "{\"name\":\"Security Team\",\"permissions\":[{\"name\":\"VIEW_PORTFOLIO\"}]}");
        var id = await Client(fake).Client.KeyIdentityAsync(Ct);
        Assert.Equal(("team", "Security Team"), (id.Kind, id.Name));
        Assert.Equal(["VIEW_PORTFOLIO"], id.Permissions);
    }

    [Fact]
    public async Task Service_account_key_reads_its_own_permissions()
    {
        var fake = new FakeHttp().On("api/v1/user/self/permissions", "[{\"name\":\"VIEW_PORTFOLIO\"},{\"name\":\"VIEW_VULNERABILITY\"}]");
        var id = await Client(fake).Client.KeyIdentityAsync(Ct);
        Assert.Equal("service account", id.Kind);
        Assert.Equal(2, id.Permissions.Count);
    }

    [Fact]
    public async Task Rejected_key_is_unauthorized_and_scrubbed()
    {
        var fake = new FakeHttp().On("api/v1/project", $"invalid key {Fake.ApiKey}", HttpStatusCode.Unauthorized);
        var ex = await Assert.ThrowsAsync<DTrackApiException>(() => Client(fake).Client.ListProjectsAsync(Ct));
        Assert.Equal(DTrackErrorKind.Unauthorized, ex.Kind);
        Assert.DoesNotContain(Fake.ApiKey, ex.Message);
    }

    [Fact]
    public async Task Forbidden_names_the_missing_permission()
    {
        var fake = new FakeHttp().On("api/v1/violation/project", "", HttpStatusCode.Forbidden);
        var ex = await Assert.ThrowsAsync<DTrackApiException>(() => Client(fake).Client.ViolationsAsync("p", false, Ct));
        Assert.Contains("VIEW_POLICY_VIOLATION", ex.Message);
    }

    [Fact]
    public async Task Rate_limit_is_retried_once()
    {
        var fake = new FakeHttp()
            .On("api/v1/project", "", (HttpStatusCode)429, TimeSpan.FromSeconds(1))
            .On("api/v1/project", "[]", headers: Total(0));
        await Client(fake).Client.ListProjectsAsync(Ct);
        Assert.Equal(2, fake.Requests.Count);
    }

    [Fact]
    public async Task Writer_puts_the_analysis_with_isSuppressed()
    {
        var fake = new FakeHttp { AllowWrites = true }.On("api/v1/analysis", "{\"analysisState\":\"NOT_AFFECTED\",\"isSuppressed\":true}");
        var writer = new DTrackWriter(Client(fake).Http);
        var a = await writer.SetAnalysisAsync(new AnalysisUpdate
        {
            ProjectUuid = "p",
            ComponentUuid = "c",
            VulnerabilityUuid = "v",
            State = "NOT_AFFECTED",
            Justification = "CODE_NOT_REACHABLE",
            Details = "Not reachable.",
            Comment = "Set by Max Muster via Claude Code (DTrack MCP)",
            Suppressed = true,
        }, Ct);
        var r = Assert.Single(fake.Requests);
        Assert.Equal("PUT", r.Method);
        var body = System.Text.Json.Nodes.JsonNode.Parse(r.Body!)!;
        Assert.Equal("NOT_AFFECTED", body["analysisState"]!.GetValue<string>());
        Assert.Equal("CODE_NOT_REACHABLE", body["analysisJustification"]!.GetValue<string>());
        Assert.True(body["isSuppressed"]!.GetValue<bool>());
        Assert.Null(body["suppressed"]);
        Assert.Equal("NOT_AFFECTED", a.State);
    }

    [Fact]
    public async Task Writer_put_is_not_repeated_after_a_server_error()
    {
        var fake = new FakeHttp { AllowWrites = true }.On("api/v1/analysis", "", HttpStatusCode.ServiceUnavailable);
        var writer = new DTrackWriter(Client(fake).Http);
        await Assert.ThrowsAsync<DTrackApiException>(() => writer.SetAnalysisAsync(new AnalysisUpdate { ProjectUuid = "p", ComponentUuid = "c", VulnerabilityUuid = "v", State = "IN_TRIAGE" }, Ct));
        Assert.Single(fake.Requests);
    }
}
