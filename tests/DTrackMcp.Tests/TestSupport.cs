using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using DTrackMcp.Core;
using DTrackMcp.Core.Audit;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.Ipc;
using DTrackMcp.Core.Permissions;
using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Tools;

namespace DTrackMcp.Tests;

/// <summary>Placeholder values only – no real servers or API keys in tests.</summary>
internal static class Fake
{
    public const string Url = "https://dtrack.example.local";
    public const string ApiKey = "odt_FAKEfakeFAKEfake0123456789abcdef";
}

internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dtrackmcp-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public AppPaths AppPaths => new(Path);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

/// <summary>Reversible fake for DPAPI; rejects blobs it did not create.</summary>
internal sealed class FakeProtector : ISecretProtector
{
    private static readonly byte[] Magic = "FAKE"u8.ToArray();

    public byte[] Protect(byte[] plain) => [.. Magic, .. plain.Select(b => (byte)(b ^ 0x5A))];

    public byte[] Unprotect(byte[] blob)
    {
        if (blob.Length < Magic.Length || !blob.AsSpan(0, Magic.Length).SequenceEqual(Magic))
        {
            throw new CryptographicException("not ours");
        }

        return blob.Skip(Magic.Length).Select(b => (byte)(b ^ 0x5A)).ToArray();
    }
}

/// <summary>Manager stand-in: answers approvals with a fixed outcome and records the requests.</summary>
internal sealed class FakeManager(ApprovalOutcome outcome) : IManagerChannel
{
    public List<ApprovalRequest> Requests { get; } = [];

    public bool IsPaused { get; set; }

    public TimeSpan ApprovalTimeout => TimeSpan.FromMinutes(2);

    public void SetClientName(string clientName)
    {
    }

    public void NotifyCall()
    {
    }

    public Task<ApprovalOutcome> RequestApprovalAsync(ApprovalRequest request, CancellationToken ct)
    {
        Requests.Add(request);
        return Task.FromResult(outcome);
    }
}

/// <summary>Fixed clock for cache tests.</summary>
internal sealed class ManualTime(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Returns sessions over a <see cref="FakeDTrack"/> without HTTP or detection.</summary>
internal sealed class FakeSessionFactory(IDTrackClient dt, ServerSettings settings, AppPaths paths, IDTrackWriter? writer = null) : IDTrackSessionFactory
{
    private DTrackSession? _session;

    public int Created { get; private set; }

    public Task<DTrackSession> GetAsync(Connection connection, string apiKey, CancellationToken ct)
    {
        if (_session is null)
        {
            Created++;
            _session = new DTrackSession(connection, dt, settings, writer ?? dt as IDTrackWriter, new Core.Hierarchy.HierarchyStore(paths));
        }

        _session.Connection = connection;
        return Task.FromResult(_session);
    }
}

/// <summary>One configured connection PROD over the sample data, plus executor and audit access.</summary>
internal sealed class Harness : IDisposable
{
    private readonly TempDir _dir = new();

    public Harness(FakeDTrack? dt = null, ServerSettings? settings = null, IManagerChannel? manager = null, Action<Connection>? configure = null, bool withKey = true, TimeProvider? time = null, bool applyTree = true, IDTrackClient? client = null)
    {
        Paths = _dir.AppPaths;
        Store = new ConnectionStore(Paths, new FakeProtector());
        DT = dt ?? FakeDTrack.Sample();
        Settings = settings ?? new ServerSettings();
        Connection = new Connection
        {
            Name = "PROD",
            Url = Fake.Url,
            IsDefault = true,
            Detected = new DetectedServer(DT.Capabilities.Version, DateTimeOffset.UnixEpoch),
            Rights = new KeyRights(DT.Permissions, DateTimeOffset.UnixEpoch),
        };
        configure?.Invoke(Connection);
        Store.Save(Connection, withKey ? Fake.ApiKey : null);
        if (applyTree)
        {
            new Core.Hierarchy.HierarchyStore(Paths).Save(Connection.Id, DTrackSession.BuildTree(DT.Projects).All, DateTimeOffset.UnixEpoch);
        }

        Audit = new AuditLog(Paths);
        Permissions = new PermissionStore(Paths);
        Manager = manager ?? new FakeManager(ApprovalOutcome.ManagerUnavailable);
        Sessions = new FakeSessionFactory(client ?? DT, Settings, Paths, DT);
        Executor = new ToolExecutor(Store, Sessions, Audit, Permissions, Manager, time);
    }

    public AppPaths Paths { get; }

    public ConnectionStore Store { get; }

    public FakeDTrack DT { get; }

    public ServerSettings Settings { get; }

    public Connection Connection { get; }

    public AuditLog Audit { get; }

    public PermissionStore Permissions { get; }

    public IManagerChannel Manager { get; }

    public FakeSessionFactory Sessions { get; }

    public ToolExecutor Executor { get; }

    /// <summary>Sets a group mode on a project (path or label) of the sample tree.</summary>
    public void SetMode(string uuid, ToolGroup group, PermissionMode mode) =>
        Permissions.Update(s => s.ForProject(Connection.Id, uuid).Groups[group] = mode);

    public Task<ToolCallResult> Call(string tool, object? args = null) =>
        Executor.ExecuteAsync(tool, ToArgs(args), "Claude Code", TestContext.Current.CancellationToken);

    /// <summary>Calls a tool that must succeed and returns (summary line, JSON body).</summary>
    public async Task<(string Summary, JsonNode Body)> Ok(string tool, object? args = null)
    {
        var r = await Call(tool, args);
        Assert.False(r.IsError, r.Text);
        var newline = r.Text.IndexOf('\n');
        return newline < 0 ? (r.Text, new JsonObject()) : (r.Text[..newline], JsonNode.Parse(r.Text[(newline + 1)..])!);
    }

    public async Task<string> Error(string tool, object? args = null)
    {
        var r = await Call(tool, args);
        Assert.True(r.IsError, r.Text);
        return r.Text;
    }

    public IReadOnlyList<AuditRecord> Records() => Audit.Read(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

    public static IReadOnlyDictionary<string, JsonElement>? ToArgs(object? args) =>
        args is null ? null : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(args));

    public void Dispose() => _dir.Dispose();
}

internal sealed record RecordedRequest(string Method, string Url, string? ApiKey, string? Body);

/// <summary>Routes requests by URL substring to canned responses (contract tests of <see cref="DTrackClient"/>).</summary>
internal sealed class FakeHttp : HttpMessageHandler
{
    private readonly List<(string Match, Queue<(HttpStatusCode Status, string Body, TimeSpan? RetryAfter, IReadOnlyDictionary<string, string>? Headers)> Responses)> _routes = [];

    public List<RecordedRequest> Requests { get; } = [];

    /// <summary>Allows PUT (writer tests); by default only GET is accepted.</summary>
    public bool AllowWrites { get; set; }

    public FakeHttp On(string match, string body, HttpStatusCode status = HttpStatusCode.OK, TimeSpan? retryAfter = null, IReadOnlyDictionary<string, string>? headers = null)
    {
        var route = _routes.FirstOrDefault(r => r.Match == match);
        if (route.Responses is null)
        {
            route = (match, new Queue<(HttpStatusCode, string, TimeSpan?, IReadOnlyDictionary<string, string>?)>());
            _routes.Add(route);
        }

        route.Responses.Enqueue((status, body, retryAfter, headers));
        return this;
    }

    public FakeHttp OnFixture(string match, string fixture) => On(match, Fixtures.Read(fixture));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!AllowWrites)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
        }

        var url = request.RequestUri!.ToString();
        var key = request.Headers.TryGetValues("X-Api-Key", out var k) ? k.FirstOrDefault() : null;
        var sent = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.Method.Method, url, key, sent));
        var route = _routes.FirstOrDefault(r => url.Contains(r.Match, StringComparison.Ordinal));
        if (route.Responses is null)
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("The resource could not be found.") };
        }

        var (status, body, retry, headers) = route.Responses.Count > 1 ? route.Responses.Dequeue() : route.Responses.Peek();
        var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
        if (retry is not null)
        {
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(retry.Value);
        }

        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
        {
            response.Headers.TryAddWithoutValidation(name, value);
        }

        return response;
    }
}

internal static class Fixtures
{
    public static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", name));
}
