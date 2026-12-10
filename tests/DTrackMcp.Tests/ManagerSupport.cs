using System.Text.Json.Nodes;
using DTrackMcp.Core.Audit;
using DTrackMcp.Core.Connections;
using DTrackMcp.Manager.Core.Clients;
using DTrackMcp.Manager.Core.Ipc;
using DTrackMcp.Manager.Core.Services;
using DTrackMcp.Manager.Core.ViewModels;

namespace DTrackMcp.Tests;

internal sealed class FakeDialogs : IDialogs
{
    public bool ConfirmAnswer { get; set; } = true;

    public bool? SaveAnswer { get; set; } = true;

    public string? SavePath { get; set; }

    public List<string> Messages { get; } = [];

    public List<string> OpenedUrls { get; } = [];

    public string? Clipboard { get; private set; }

    public bool Confirm(string title, string message)
    {
        Messages.Add("confirm: " + message);
        return ConfirmAnswer;
    }

    public bool? AskSaveChanges(string message)
    {
        Messages.Add("ask: " + message);
        return SaveAnswer;
    }

    public void Info(string title, string message) => Messages.Add("info: " + message);

    public void Error(string title, string message) => Messages.Add("error: " + message);

    public string? SaveFile(string title, string defaultName, string filter) => SavePath;

    public string? PickFolder(string title) => null;

    public void OpenUrl(string url) => OpenedUrls.Add(url);

    public void OpenFolder(string path)
    {
    }

    public void CopyText(string text) => Clipboard = text;
}

internal sealed class FakeRunKey : IRunKey
{
    public Dictionary<string, string> Values { get; } = [];

    public string? Get(string name) => Values.GetValueOrDefault(name);

    public void Set(string name, string value) => Values[name] = value;

    public void Delete(string name) => Values.Remove(name);
}

/// <summary>Dependency-Track REST answers for <see cref="ConnectionTester"/>, built from a <see cref="FakeDTrack"/>.</summary>
internal static class DtHttp
{
    /// <summary>GET api/version, api/v1/team/self (the key's permissions) and api/v1/project (the projects the key sees).</summary>
    public static FakeHttp For(FakeDTrack dt, string? version = null, IEnumerable<string>? permissions = null)
    {
        var projects = new JsonArray(dt.Projects
            .Where(p => dt.Visible is null || dt.Visible.Contains(p.Uuid))
            .Select(p => (JsonNode)new JsonObject
            {
                ["uuid"] = p.Uuid,
                ["name"] = p.Name,
                ["version"] = p.Version,
                ["active"] = p.Active,
                ["hasChildren"] = p.HasChildren,
                ["parent"] = p.ParentUuid is null ? null : new JsonObject { ["uuid"] = p.ParentUuid },
            }).ToArray());
        var team = new JsonObject
        {
            ["name"] = "Security Team",
            ["permissions"] = new JsonArray((permissions ?? dt.Permissions).Select(n => (JsonNode)new JsonObject { ["name"] = n }).ToArray()),
        };
        return new FakeHttp()
            .On("api/version", new JsonObject { ["version"] = version ?? dt.Capabilities.Version, ["application"] = "Dependency-Track" }.ToJsonString())
            .On("api/v1/team/self", team.ToJsonString())
            .On("api/v1/project", projects.ToJsonString());
    }
}

/// <summary>
/// Manager context over the sample connection PROD (applied product tree of <see cref="FakeDTrack.Sample"/>),
/// with a real pipe host, a fixed clock at local noon today and fakes for the rest.
/// </summary>
internal sealed class ManagerHarness : IAsyncDisposable
{
    public ManagerHarness(FakeHttp? http = null, Action<Connection>? configure = null, ManualTime? time = null, FakeDTrack? dt = null, bool applyTree = true)
    {
        H = new Harness(dt: dt, configure: configure, applyTree: applyTree);
        Http = http ?? DtHttp.For(H.DT);
        Time = time ?? new ManualTime(new DateTimeOffset(DateTime.Today.AddHours(12)));
        Profile = System.IO.Path.Combine(H.Paths.Root, "profile");
        Env = new ManagerEnvironment
        {
            LocalAppData = System.IO.Path.Combine(Profile, "Local"),
            AppData = System.IO.Path.Combine(Profile, "Roaming"),
            UserProfile = Profile,
            AppDirectory = System.IO.Path.Combine(Profile, "Local", "DTrackMcp", "current"),
        };
        PipeName = "dtrackmcp-test-" + Guid.NewGuid().ToString("N")[..12];
        Host = new ManagerHost(new NamedPipeServerTransport(PipeName));
        Host.Start();
        var tester = new ConnectionTester(H.Store, H.Settings, Time, () => Http);
        Ctx = new ManagerContext
        {
            Paths = H.Paths,
            Connections = H.Store,
            Permissions = H.Permissions,
            Audit = H.Audit,
            Host = Host,
            Tester = tester,
            Hierarchy = new HierarchyCatalog(H.Paths, tester, Time),
            Clients = new ClientSetupService(Env, Time),
            Autostart = new AutostartService(RunKey, Env.ManagerExePath),
            Reminders = new ReminderScheduler(H.Paths, Time),
            Environment = Env,
            Dialogs = Dialogs,
            Time = Time,
        };
        Ctx.Navigate = (k, a) => Navigations.Add((k, a));
    }

    public Harness H { get; }

    /// <summary>Answers of the next connection test; replace it to simulate a changed portfolio.</summary>
    public FakeHttp Http { get; set; }

    public ManualTime Time { get; }

    public DateTimeOffset Now => Time.Now;

    public string Profile { get; }

    public string PipeName { get; }

    public ManagerEnvironment Env { get; }

    public ManagerHost Host { get; }

    public FakeDialogs Dialogs { get; } = new();

    public FakeRunKey RunKey { get; } = new();

    public ManagerContext Ctx { get; }

    public Connection Stored => H.Store.Find("PROD")!;

    public List<(string Key, string? Arg)> Navigations { get; } = [];

    public void Log(string tool, AuditOutcome outcome, string result, string client = "claude-code", DateTimeOffset? at = null, long? findings = null, string? requestId = null) =>
        H.Audit.Append(new AuditRecord
        {
            Time = at ?? Now,
            Client = client,
            Tool = tool,
            Connection = "PROD",
            Project = "Atlas / Alpha / Alpha 3.2",
            Outcome = outcome,
            Result = result,
            DurationMs = 400,
            Findings = findings,
            RequestId = requestId,
        });

    public async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();
        H.Dispose();
    }
}

internal static class Eventually
{
    public static async Task True(Func<bool> condition, int timeoutMs = 5000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > until)
            {
                Assert.Fail("Condition not met in time.");
            }

            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }
}
