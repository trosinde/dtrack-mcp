using System.Net;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using DTrackMcp.Core;
using DTrackMcp.Core.Audit;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Hierarchy;
using DTrackMcp.Core.Ipc;
using DTrackMcp.Core.Permissions;
using DTrackMcp.Core.Writes;
using DTrackMcp.Manager.Core.Clients;
using DTrackMcp.Manager.Core.Ipc;
using DTrackMcp.Manager.Core.Services;
using DTrackMcp.Manager.Core.ViewModels;
using DTrackMcp.Manager.Platform;
using DTrackMcp.Tests;
using WriteResult = DTrackMcp.Core.Writes.WriteResult;

namespace DTrackMcp.Screenshots;

/// <summary>
/// A complete Manager on a temporary profile, with placeholder data only: connections PROD
/// (dtrack.example.local, Dependency-Track 5.2.3) and TEST (dtrack-test.example.local, key expiring soon), the
/// sample portfolio of <see cref="FakeDTrack.Sample"/>, user "Max Muster". Connection tests are answered by an
/// in-memory HTTP handler built from the same portfolio; two simulated MCP servers (Claude Code, Claude Desktop)
/// connect over a private named pipe and one of them waits for an approval.
/// </summary>
/// <remarks>
/// PROD: the key cannot see the parent project Nova (placeholder row), Lab Secret 1.0 is hidden in the Manager,
/// Triage write is Allowed on Atlas / Alpha and Findings is Ask on Atlas / Beta. TEST: Triage write is Ask on Atlas.
/// </remarks>
internal sealed class Fixture : IAsyncDisposable
{
    /// <summary>Placeholder API key, never a real one.</summary>
    public const string ApiKey = "odt_SCREENSHOTscreenshot0123456789abcdef";

    public const string ProdUrl = "https://dtrack.example.local";
    public const string TestUrl = "https://dtrack-test.example.local";

    /// <summary>Server added in the setup wizard pictures: answers like PROD (Nova not visible, so one placeholder row).</summary>
    public const string QaUrl = "https://dtrack-qa.example.local";
    public const string ProdVersion = "5.2.3";
    public const string TestVersion = "5.1.2";

    /// <summary>Placeholder user folder that replaces the temporary profile path in rendered texts.</summary>
    public const string DisplayProfile = @"C:\Users\max.muster";

    /// <summary>Placeholder Windows user name that replaces the real one in rendered texts.</summary>
    public const string DisplayUser = "max.muster";

    private readonly string _dir;
    private readonly List<ManagerChannel> _servers = [];
    private readonly CancellationTokenSource _stop = new();

    private Fixture(string dir, ManagerContext context, FakeDTrack dt, string prodId, string testId)
    {
        _dir = dir;
        Context = context;
        DT = dt;
        ProdId = prodId;
        TestId = testId;
    }

    public ManagerContext Context { get; }

    /// <summary>The sample portfolio (UUIDs, components, analyses).</summary>
    public FakeDTrack DT { get; }

    /// <summary>The temporary user profile; shown as <see cref="DisplayProfile"/> in the pictures.</summary>
    public string Profile => Path.Combine(_dir, "profile");

    /// <summary>Connection PROD (default).</summary>
    public string ProdId { get; }

    /// <summary>Connection TEST.</summary>
    public string TestId { get; }

    public static async Task<Fixture> CreateAsync(Dispatcher dispatcher)
    {
        var dir = Path.Combine(Path.GetTempPath(), "dtrackmcp-screenshots", Guid.NewGuid().ToString("N"));
        var profile = Path.Combine(dir, "profile");
        Directory.CreateDirectory(profile);
        var paths = new AppPaths(Path.Combine(dir, "data"));
        paths.EnsureCreated();

        var env = new ManagerEnvironment
        {
            LocalAppData = Path.Combine(profile, "AppData", "Local"),
            AppData = Path.Combine(profile, "AppData", "Roaming"),
            UserProfile = profile,
            AppDirectory = Path.Combine(profile, "AppData", "Local", "DTrackMcp", "current"),
            Version = "1.0.0",
        };
        Directory.CreateDirectory(env.AppDirectory);

        var dt = FakeDTrack.Sample(ProdVersion);
        // The PROD key cannot see the parent project Nova: Gamma 2.0 hangs below a placeholder.
        // Dependency-Track names the parent in the project list even when the key cannot open it.
        var prodVisible = dt.Projects.Where(p => p.Uuid != FakeDTrack.Nova)
            .Select(p => p.ParentUuid == FakeDTrack.Nova ? p with { ParentName = "Nova" } : p).ToList();

        var settings = new ServerSettings();
        var store = new ConnectionStore(paths, new PlainProtector());
        var now = DateTimeOffset.Now;
        var prod = new Connection
        {
            Name = "PROD",
            Url = ProdUrl,
            IsDefault = true,
            KeyExpiresAt = now.AddDays(120),
            ReminderDays = 14,
            Detected = new DetectedServer(ProdVersion, now.AddHours(-2)),
            Rights = new KeyRights(FakeDTrack.AllRights, now.AddHours(-2)),
            HiddenProjects = [FakeDTrack.Secret],
            AuditComment = true,
        };
        store.Save(prod, ApiKey);
        var test = new Connection
        {
            Name = "TEST",
            Url = TestUrl,
            KeyExpiresAt = now.AddDays(5),
            ReminderDays = 7,
            Detected = new DetectedServer(TestVersion, now.AddDays(-1)),
            Rights = new KeyRights(FakeDTrack.AllRights, now.AddDays(-1)),
            AuditComment = true,
        };
        store.Save(test, ApiKey);

        var hierarchy = new HierarchyStore(paths);
        hierarchy.Save(prod.Id, DTrackSession.BuildTree(prodVisible).All, now.AddHours(-2));
        hierarchy.Save(test.Id, DTrackSession.BuildTree(dt.Projects).All, now.AddDays(-1));

        var permissions = new PermissionStore(paths);
        var modes = new PermissionSettings();
        var alpha = modes.ForProject(prod.Id, FakeDTrack.Alpha);
        alpha.Label = "Atlas / Alpha";
        alpha.Groups[ToolGroup.TriageWrite] = PermissionMode.Allowed;
        var beta = modes.ForProject(prod.Id, FakeDTrack.Beta);
        beta.Label = "Atlas / Beta";
        beta.Groups[ToolGroup.Findings] = PermissionMode.Ask;
        var testBalances = modes.ForProject(test.Id, FakeDTrack.Atlas);
        testBalances.Label = "Atlas";
        testBalances.Groups[ToolGroup.TriageWrite] = PermissionMode.Ask;
        permissions.Save(modes);

        var audit = new AuditLog(paths);
        SeedLog(audit);
        SeedJob(paths, audit, dt, prod.Id);

        var host = new ManagerHost(new NamedPipeServerTransport(PipeNames.ForCurrentUser()));
        host.Start();

        var clients = new ClientSetupService(env);
        clients.WriteClaudeDesktop();
        clients.WriteEntry(clients.ClaudeCodeConfig, ["mcpServers", ClientSetupService.ServerName], clients.ClaudeDesktopEntry());

        var tester = new ConnectionTester(store, settings, handler: () => new DtHttp(dt, prodVisible));
        var context = new ManagerContext
        {
            Paths = paths,
            Connections = store,
            Permissions = permissions,
            Audit = audit,
            Host = host,
            Tester = tester,
            Hierarchy = new HierarchyCatalog(paths, tester),
            Clients = clients,
            Autostart = new AutostartService(new MemoryRunKey(), env.ManagerExePath),
            Reminders = new ReminderScheduler(paths),
            Environment = env,
            Dialogs = new SilentDialogs(),
            Dispatcher = new WpfDispatcher(dispatcher),
            Settings = settings,
            UpdateStatus = "Updates: up to date",
        };

        var fixture = new Fixture(dir, context, dt, prod.Id, test.Id);
        await fixture.ConnectServersAsync(host);
        return fixture;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        foreach (var s in _servers)
        {
            await s.DisposeAsync();
        }

        await Context.Host.DisposeAsync();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static void SeedLog(AuditLog audit)
    {
        const string alpha31 = "Atlas / Alpha / Alpha 3.1";
        const string alpha32 = "Atlas / Alpha / Alpha 3.2";
        const string beta10 = "Atlas / Beta / Beta 1.0";
        var now = DateTimeOffset.Now;
        var calls = new (int MinutesAgo, string Client, string Tool, string? Connection, string? Project, AuditOutcome Outcome, string Result, long? Findings, long Ms)[]
        {
            (2, "Claude Code", "dtrack_find_affected", "PROD", null, AuditOutcome.Ok, "OK", 4, 640),
            (3, "Claude Code", "dtrack_get_findings", "PROD", alpha32, AuditOutcome.Ok, "OK", 2, 820),
            (5, "Claude Code", "dtrack_get_analysis", "PROD", alpha31, AuditOutcome.Ok, "OK", 1, 450),
            (9, "Claude Desktop", "dtrack_get_vulnerability", "PROD", null, AuditOutcome.Ok, "OK", 1, 310),
            (14, "Claude Desktop", "dtrack_get_policy_violations", "PROD", alpha31, AuditOutcome.Ok, "OK", 1, 380),
            (21, "Claude Desktop", "dtrack_get_findings", "TEST", beta10, AuditOutcome.Error, "Dependency-Track did not answer within 30 s", null, 30000),
            (26, "Claude Code", "dtrack_get_findings", "PROD", beta10, AuditOutcome.Denied, "Denied by the user.", null, 0),
            (33, "Claude Code", "dtrack_diff_findings", "PROD", "Atlas / Alpha", AuditOutcome.Ok, "OK", 3, 960),
            (55, "Claude Code", "dtrack_get_findings", "PROD", "Lab Secret 1.0", AuditOutcome.Blocked, "no access – Lab Secret 1.0 is marked not visible", null, 0),
            (68, "Claude Desktop", "dtrack_list_connections", null, null, AuditOutcome.Ok, "OK", null, 20),
        };
        foreach (var c in calls)
        {
            audit.Append(new AuditRecord
            {
                Time = now.AddMinutes(-c.MinutesAgo),
                Client = c.Client,
                Tool = c.Tool,
                Connection = c.Connection,
                Project = c.Project,
                Outcome = c.Outcome,
                Result = c.Result,
                Findings = c.Findings,
                DurationMs = c.Ms,
            });
        }
    }

    /// <summary>
    /// Copy job j-3f7a9c21 on PROD: the assessment of CVE-2021-44832 from Alpha 3.1 copied to Alpha 3.2 (done) and
    /// Alpha 3.0 (skipped, already assessed); with its dry run and execute records. Allowed on Atlas / Alpha, so not asked.
    /// </summary>
    private static void SeedJob(AppPaths paths, AuditLog audit, FakeDTrack dt, string prodId)
    {
        var now = DateTimeOffset.Now;
        var vuln = dt.VulnById(FakeDTrack.Log4j44832);
        JobFinding Finding(string project, string path, string result, string? reason, string before, string? after)
        {
            var component = dt.Component(project, "log4j-core");
            return new JobFinding(component.Uuid + ":" + vuln.Uuid, path, vuln.VulnId, component.Display, result, reason, before, after);
        }

        var job = new WriteJob
        {
            JobId = "j-3f7a9c21",
            Time = now.AddMinutes(-1),
            Client = "Claude Code",
            User = DisplayUser,
            Tool = "dtrack_copy_analysis",
            Step = WriteStep.Execute,
            ConnectionId = prodId,
            Connection = "PROD",
            Summary = $"copy {WriteText.StateName("NOT_AFFECTED")} for {vuln.VulnId} from Alpha 3.1 to Atlas / Alpha / Alpha 3.2",
            PreviewId = "p-7f3a9c21",
            Findings =
            [
                Finding(FakeDTrack.Alpha32, "Atlas / Alpha / Alpha 3.2", WriteResult.Done, null, "IN_TRIAGE", "NOT_AFFECTED"),
                Finding(FakeDTrack.Alpha30, "Atlas / Alpha / Alpha 3.0", WriteResult.Skipped, WriteReasons.AlreadyAssessed, "EXPLOITABLE", null),
            ],
        };
        new JobStore(paths).Save(job);
        audit.Append(new AuditRecord
        {
            Time = now.AddMinutes(-3), Client = "Claude Code", Tool = job.Tool, Connection = "PROD", Project = "Atlas / Alpha / Alpha 3.0, Atlas / Alpha / Alpha 3.2",
            Outcome = AuditOutcome.Ok, Result = "OK · preview " + job.PreviewId, Findings = 1, DurationMs = 710, Step = WriteStep.DryRun, PreviewId = job.PreviewId,
        });
        audit.Append(new AuditRecord
        {
            Time = job.Time, Client = "Claude Code", Tool = job.Tool, Connection = "PROD", Project = "Atlas / Alpha / Alpha 3.2",
            Outcome = AuditOutcome.Ok, Result = "1 done, 1 skipped, 0 failed", Findings = 1, DurationMs = 930, IsWrite = true,
            Step = WriteStep.Execute, PreviewId = job.PreviewId, JobId = job.JobId, Done = 1, Skipped = 1, Failed = 0,
        });
    }

    /// <summary>
    /// Approval of dtrack_copy_analysis on TEST (Triage write Ask on Atlas): ‹not affected› / CODE_NOT_REACHABLE for
    /// CVE-2021-44832 from Alpha 3.1 to Alpha 3.2; Alpha 3.0 is skipped (already assessed).
    /// </summary>
    public ApprovalRequest CopyRequest()
    {
        var vuln = DT.VulnById(FakeDTrack.Log4j44832);
        var source = DT.AnalysisOf(FakeDTrack.Alpha31, "log4j-core", FakeDTrack.Log4j44832);
        var phrase = $"copy {WriteText.StateName("NOT_AFFECTED")} for {vuln.VulnId} from Alpha 3.1 to Atlas / Alpha / Alpha 3.2";
        var before = new AnalysisValuesSet("IN_TRIAGE", null, null, false, null);
        var after = new AnalysisValuesSet("NOT_AFFECTED", "CODE_NOT_REACHABLE", null, false, source.Details);
        return new ApprovalRequest
        {
            Client = "Claude Code",
            Tool = "dtrack_copy_analysis",
            Connection = "TEST",
            Projects = ["Atlas / Alpha / Alpha 3.2"],
            Chain = [FakeDTrack.Alpha32, FakeDTrack.Alpha, FakeDTrack.Atlas],
            FindingCount = 1,
            Title = "Claude Code wants to " + phrase,
            Summary = $"dtrack_copy_analysis {vuln.VulnId} · 1 finding · 1 skipped",
            CreatedAt = DateTimeOffset.Now,
            ExpiresAt = DateTimeOffset.Now.AddMinutes(2),
            ProcessId = Environment.ProcessId,
            Write = new WriteApproval
            {
                Action = "copy analysis",
                Phrase = phrase,
                ButtonText = "copy 1",
                Count = 1,
                Skipped = 1,
                PreviewId = "p-5c81d0e4",
                PreviewAt = DateTimeOffset.Now.AddMinutes(-2),
                ChangedSince = 0,
                Comment = "Copied from Alpha 3.1 via MCP\n\n" + Core.Writes.Attribution.Line(DisplayUser, "Claude Code", DateTimeOffset.Now.AddMinutes(-2)),
                Details = after.Details,
                Source = "Atlas / Alpha / Alpha 3.1",
                State = after.State,
                Justification = after.Justification,
                Suppressed = false,
                First =
                [
                    new ApprovalFinding("Atlas / Alpha / Alpha 3.2", "3.2", DT.Component(FakeDTrack.Alpha32, "log4j-core").Display, vuln.VulnId, WriteText.Changes(before, after))
                    {
                        StateBefore = before.State,
                        StateAfter = after.State,
                    },
                    new ApprovalFinding("Atlas / Alpha / Alpha 3.0", "3.0", DT.Component(FakeDTrack.Alpha30, "log4j-core").Display, vuln.VulnId, "")
                    {
                        StateBefore = "EXPLOITABLE",
                        SkipReason = WriteReasons.AlreadyAssessed,
                    },
                ],
            },
        };
    }

    private async Task ConnectServersAsync(ManagerHost host)
    {
        // Client names as the MCP clients report them in their handshake.
        foreach (var name in new[] { "claude-code", "claude-ai" })
        {
            var channel = new ManagerChannel(new NamedPipeClientTransport(PipeNames.ForCurrentUser()), version: "1.0.0");
            channel.SetClientName(name);
            channel.Start();
            _servers.Add(channel);
        }

        for (var i = 0; i < 100 && host.Servers.Count < _servers.Count; i++)
        {
            await Task.Delay(100);
        }

        foreach (var s in _servers)
        {
            s.NotifyCall();
        }

        // Left open on purpose: the log page, the tray menu and the read approval window show it.
        _ = _servers[0].RequestApprovalAsync(new ApprovalRequest
        {
            Client = "Claude Code",
            Tool = "dtrack_get_findings",
            Connection = "PROD",
            Projects = ["Atlas / Beta / Beta 1.0"],
            Chain = [FakeDTrack.Beta10, FakeDTrack.Beta, FakeDTrack.Atlas],
            Title = "Claude Code wants to read findings in Atlas / Beta / Beta 1.0",
            Summary = "dtrack_get_findings · PROD · Atlas / Beta / Beta 1.0",
            CreatedAt = DateTimeOffset.Now,
            ExpiresAt = DateTimeOffset.Now.AddMinutes(2),
            ProcessId = Environment.ProcessId,
        }, _stop.Token);

        for (var i = 0; i < 100 && host.PendingApprovals.Count == 0; i++)
        {
            await Task.Delay(100);
        }
    }

    /// <summary>
    /// Dependency-Track REST answers for <see cref="ConnectionTester"/> (GET only): api/version,
    /// api/v1/team/self (the key's permissions) and api/v1/project. PROD and QA (setup wizard) see <c>prodVisible</c>, TEST everything.
    /// Same answers as DtHttp in the unit tests (tests/DTrackMcp.Tests/ManagerSupport.cs).
    /// </summary>
    private sealed class DtHttp(FakeDTrack dt, IReadOnlyList<DtProject> prodVisible) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Get)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.MethodNotAllowed));
            }

            var uri = request.RequestUri!;
            var isTest = uri.Host.StartsWith("dtrack-test", StringComparison.OrdinalIgnoreCase);
            var url = uri.ToString();
            string? body = null;
            if (url.Contains("api/version", StringComparison.Ordinal))
            {
                body = new JsonObject { ["version"] = isTest ? TestVersion : ProdVersion, ["application"] = "Dependency-Track" }.ToJsonString();
            }
            else if (url.Contains("api/v1/team/self", StringComparison.Ordinal))
            {
                body = new JsonObject
                {
                    ["name"] = "Security Team",
                    ["permissions"] = new JsonArray(dt.Permissions.Select(n => (JsonNode)new JsonObject { ["name"] = n }).ToArray()),
                }.ToJsonString();
            }
            else if (url.Contains("api/v1/project", StringComparison.Ordinal))
            {
                body = new JsonArray((isTest ? dt.Projects : prodVisible).Select(p => (JsonNode)new JsonObject
                {
                    ["uuid"] = p.Uuid,
                    ["name"] = p.Name,
                    ["version"] = p.Version,
                    ["active"] = p.Active,
                    ["hasChildren"] = p.HasChildren,
                    ["parent"] = p.ParentUuid is null ? null : new JsonObject { ["uuid"] = p.ParentUuid, ["name"] = p.ParentName },
                }).ToArray()).ToJsonString();
            }

            return Task.FromResult(body is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("The resource could not be found.") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    /// <summary>Placeholder keys only; nothing secret to protect.</summary>
    private sealed class PlainProtector : ISecretProtector
    {
        public byte[] Protect(byte[] plain) => plain;

        public byte[] Unprotect(byte[] blob) => blob;
    }

    private sealed class MemoryRunKey : IRunKey
    {
        private readonly Dictionary<string, string> _values = [];

        public string? Get(string name) => _values.GetValueOrDefault(name);

        public void Set(string name, string value) => _values[name] = value;

        public void Delete(string name) => _values.Remove(name);
    }

    private sealed class SilentDialogs : IDialogs
    {
        public bool Confirm(string title, string message) => false;

        public bool? AskSaveChanges(string message) => null;

        public void Info(string title, string message) => Console.WriteLine($"[info] {title}: {message}");

        public void Error(string title, string message) => Console.Error.WriteLine($"[error] {title}: {message}");

        public string? SaveFile(string title, string defaultName, string filter) => null;

        public string? PickFolder(string title) => null;

        public void OpenUrl(string url)
        {
        }

        public void OpenFolder(string path)
        {
        }

        public void CopyText(string text)
        {
        }
    }
}
