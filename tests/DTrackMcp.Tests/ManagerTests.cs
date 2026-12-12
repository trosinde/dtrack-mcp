using System.Net;
using DTrackMcp.Core;
using DTrackMcp.Core.Audit;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Hierarchy;
using DTrackMcp.Core.Ipc;
using DTrackMcp.Core.Permissions;
using DTrackMcp.Core.Tools;
using DTrackMcp.Manager.Core.Clients;
using DTrackMcp.Manager.Core.Services;
using DTrackMcp.Manager.Core.ViewModels;
using Jobs = DTrackMcp.Core.Writes;

namespace DTrackMcp.Tests;

public class ExpiryTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);

    private static Connection With(int? days, int reminder = 7) => new()
    {
        Name = "PROD",
        ReminderDays = reminder,
        KeyExpiresAt = days is { } d ? new DateTimeOffset(Today.AddDays(d).ToDateTime(new TimeOnly(12, 0))) : null,
    };

    [Fact]
    public void Traffic_light_follows_expiry_and_reminder_days()
    {
        Assert.Equal(StatusLevel.Ok, ExpiryClassifier.Classify(With(null), Today).Level);
        Assert.Equal("no expiry", ExpiryClassifier.Classify(With(null), Today).ExpiryText);
        Assert.Equal(StatusLevel.Ok, ExpiryClassifier.Classify(With(30), Today).Level);
        Assert.Equal(StatusLevel.Warning, ExpiryClassifier.Classify(With(5), Today).Level);
        Assert.Equal("in 5 days", ExpiryClassifier.Classify(With(5), Today).ExpiryText);
        Assert.Equal(StatusLevel.Ok, ExpiryClassifier.Classify(With(5, reminder: 3), Today).Level);
        Assert.Equal(StatusLevel.Error, ExpiryClassifier.Classify(With(-1), Today).Level);
        Assert.Equal("expired", ExpiryClassifier.Classify(With(-1), Today).ExpiryText);
    }

    [Fact]
    public void Auth_failure_and_missing_key_are_red()
    {
        var i = With(30);
        i.LastAuthFailure = DateTimeOffset.UnixEpoch;
        Assert.Equal(("401", StatusLevel.Error), (ExpiryClassifier.Classify(i, Today).StatusText, ExpiryClassifier.Classify(i, Today).Level));
        Assert.Equal(ExpiryClassifier.NoToken, ExpiryClassifier.Classify(With(30), Today, tokenReadable: false).StatusText);
    }

    [Fact]
    public void Reminder_is_shown_once_a_day()
    {
        using var dir = new TempDir();
        var time = new ManualTime(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
        var reminders = new ReminderScheduler(dir.AppPaths, time);
        var soon = new Connection { Id = "a", Name = "PROD", KeyExpiresAt = time.Now.AddDays(3) };
        var later = new Connection { Id = "b", Name = "TEST", KeyExpiresAt = time.Now.AddDays(60) };

        var due = reminders.Due([soon, later]);
        Assert.Equal("API key for PROD expires in 3 days", Assert.Single(due).Text);
        reminders.MarkShown(due.Select(d => d.Connection));
        Assert.Empty(reminders.Due([soon, later]));
        time.Now = time.Now.AddDays(1);
        Assert.Single(reminders.Due([soon, later]));
    }
}

public class ConnectionTesterTests
{
    [Fact]
    public async Task Success_stores_version_and_rights_and_clears_auth_failure()
    {
        await using var m = new ManagerHarness(configure: i =>
        {
            i.LastAuthFailure = DateTimeOffset.UnixEpoch;
            i.Rights = null;
        });
        var result = await m.Ctx.Tester.TestAsync(m.Stored, ct: TestContext.Current.CancellationToken);

        Assert.True(result.Ok, result.Error);
        Assert.Equal("5.2.3", result.Capabilities!.Version);
        Assert.Equal(("team", "Security Team"), (result.Identity!.Kind, result.Identity.Name));
        Assert.Equal(6, result.Tree.Leaves().Count);
        Assert.Empty(result.Changes);
        var stored = m.Stored;
        Assert.Null(stored.LastAuthFailure);
        Assert.Equal(new DetectedServer("5.2.3", m.Now), stored.Detected);
        Assert.Equal(FakeDTrack.AllRights, stored.Rights!.Permissions);
        Assert.All(m.Http.Requests, r => Assert.Equal(Fake.ApiKey, r.ApiKey));
    }

    [Fact]
    public async Task Rejected_key_is_recorded_and_never_echoed()
    {
        var http = new FakeHttp()
            .On("api/version", "{\"version\":\"5.2.3\",\"application\":\"Dependency-Track\"}")
            .On("api/v1/team/self", "{\"message\":\"bad key " + Fake.ApiKey + "\"}", HttpStatusCode.Unauthorized);
        await using var m = new ManagerHarness(http);
        var result = await m.Ctx.Tester.TestAsync(m.Stored, ct: TestContext.Current.CancellationToken);

        Assert.False(result.Ok);
        Assert.Equal(DTrackErrorKind.Unauthorized, result.ErrorKind);
        Assert.DoesNotContain(Fake.ApiKey, result.Error);
        Assert.Equal(m.Now, m.Stored.LastAuthFailure);
    }

    [Fact]
    public async Task New_key_is_tested_without_saving()
    {
        const string newKey = "odt_NEWfakeNEWfake0123456789abcdef";
        await using var m = new ManagerHarness();
        var before = m.Stored;
        var result = await m.Ctx.Tester.TestAsync(before, newKey, persist: false, ct: TestContext.Current.CancellationToken);

        Assert.True(result.Ok, result.Error);
        Assert.Contains(m.Http.Requests, r => r.ApiKey == newKey);
        Assert.DoesNotContain(m.Http.Requests, r => r.ApiKey == Fake.ApiKey);
        Assert.Equal(before.Detected, m.Stored.Detected);
        Assert.Equal(Fake.ApiKey, m.H.Store.GetApiKey(m.Stored));
    }

    [Fact]
    public async Task Version_before_5_is_refused_but_recorded()
    {
        await using var m = new ManagerHarness();
        m.Http = DtHttp.For(m.H.DT, version: "4.12.7");
        var result = await m.Ctx.Tester.TestAsync(m.Stored, ct: TestContext.Current.CancellationToken);

        Assert.False(result.Ok);
        Assert.Equal(DTrackErrorKind.UnsupportedVersion, result.ErrorKind);
        Assert.Contains("not supported", result.Error);
        Assert.Equal("4.12.7", m.Stored.Detected!.Version);
        Assert.DoesNotContain(m.Http.Requests, r => r.Url.Contains("api/v1/project", StringComparison.Ordinal));
    }
}

public class HierarchyCatalogTests
{
    private const string Alpha33 = "0b000000-0000-4000-8000-000000000033";

    private static DtProject NewXpr33() => new(Alpha33, "Alpha", "3.3", FakeDTrack.Alpha, true, false, null, [], null);

    [Fact]
    public async Task Rescan_shows_changes_and_apply_takes_them_over()
    {
        await using var m = new ManagerHarness();
        var dt = m.H.DT;
        var id = m.H.Connection.Id;
        var beta10 = dt.Projects.FindIndex(p => p.Uuid == FakeDTrack.Beta10);
        dt.Projects[beta10] = dt.Projects[beta10] with { ParentUuid = FakeDTrack.Alpha };
        dt.Projects.Add(NewXpr33());
        dt.Visible = dt.Projects.Select(p => p.Uuid).Where(u => u != FakeDTrack.Secret).ToHashSet();
        m.Http = DtHttp.For(dt);

        var (scan, error) = await m.Ctx.Hierarchy.RescanAsync(m.Stored, TestContext.Current.CancellationToken);

        Assert.Null(error);
        Assert.Equal(
            [
                new HierarchyChange(HierarchyChangeKind.New, Alpha33, null, "Atlas / Alpha / Alpha 3.3"),
                new HierarchyChange(HierarchyChangeKind.Moved, FakeDTrack.Beta10, "Atlas / Beta / Beta 1.0", "Atlas / Alpha / Beta 1.0"),
                new HierarchyChange(HierarchyChangeKind.Removed, FakeDTrack.Secret, "Lab Secret 1.0", null),
            ],
            scan!.Changes);

        // Until applied, permissions and paths keep the old tree.
        var applied = m.Ctx.Hierarchy.TreeOf(id);
        Assert.NotNull(applied.Find(FakeDTrack.Secret));
        Assert.Null(applied.Find(Alpha33));
        Assert.Equal("Atlas / Beta / Beta 1.0", applied.PathOf(FakeDTrack.Beta10));

        Assert.True(m.Ctx.Hierarchy.Apply(id));
        var tree = m.Ctx.Hierarchy.TreeOf(id);
        Assert.Null(tree.Find(FakeDTrack.Secret));
        Assert.Equal("Atlas / Alpha / Alpha 3.3", tree.PathOf(Alpha33));
        Assert.Equal("Atlas / Alpha / Beta 1.0", tree.PathOf(FakeDTrack.Beta10));
        Assert.Empty(m.Ctx.Hierarchy.LastScan(id)!.Changes);
        Assert.Equal(m.Now, m.Ctx.Hierarchy.Applied(id)!.AppliedAt);
    }

    [Fact]
    public async Task Remembered_scan_is_used_until_applied_and_forget_removes_both()
    {
        await using var m = new ManagerHarness(applyTree: false);
        var id = m.H.Connection.Id;
        var catalog = m.Ctx.Hierarchy;
        Assert.Null(catalog.Applied(id));
        Assert.Equal(0, catalog.TreeOf(id).Count);
        Assert.False(catalog.Apply(id));

        var tree = DTrackSession.BuildTree(m.H.DT.Projects);
        catalog.Remember(id, new ConnectionTestResult(true, null, m.H.DT.Projects, null) { Tree = tree });
        Assert.Equal(10, catalog.TreeOf(id).Count);
        Assert.Null(catalog.Applied(id));

        Assert.True(catalog.Apply(id));
        Assert.Equal(10, catalog.Applied(id)!.Projects.Count);
        Assert.True(File.Exists(m.H.Paths.HierarchyFile(id)));

        catalog.Forget(id);
        Assert.Null(catalog.Applied(id));
        Assert.Null(catalog.LastScan(id));
        Assert.False(File.Exists(m.H.Paths.HierarchyFile(id)));
    }

    [Fact]
    public async Task Apply_tree_stores_without_placeholders()
    {
        await using var m = new ManagerHarness(applyTree: false);
        var id = m.H.Connection.Id;
        var visible = m.H.DT.Projects.Where(p => p.Uuid != FakeDTrack.Atlas).ToList();
        m.Ctx.Hierarchy.ApplyTree(id, DTrackSession.BuildTree(visible));

        var applied = m.Ctx.Hierarchy.Applied(id)!;
        Assert.Equal(9, applied.Projects.Count);
        Assert.DoesNotContain(applied.Projects, p => p.IsPlaceholder);
        Assert.True(applied.Tree().Find(FakeDTrack.Atlas)!.IsPlaceholder);
        Assert.Empty(m.Ctx.Hierarchy.LastScan(id)!.Changes);
    }
}

public class ManagerHostTests
{
    [Fact]
    public async Task Server_registers_and_approval_round_trips()
    {
        await using var m = new ManagerHarness();
        await using var channel = new ManagerChannel(new NamedPipeClientTransport(m.PipeName), TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(100));
        channel.SetClientName("claude-code");
        channel.Start();
        await Eventually.True(() => m.Host.Servers.Count == 1);
        Assert.Equal("claude-code", m.Host.Servers[0].ClientName);

        string? requested = null;
        m.Host.ApprovalRequested += (_, r) => requested = r.RequestId;
        var request = new ApprovalRequest { Client = "claude-code", Tool = "dtrack_set_analysis", Connection = "PROD", Projects = ["Atlas / Alpha / Alpha 3.2"], ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(2) };
        var answer = channel.RequestApprovalAsync(request, TestContext.Current.CancellationToken);
        await Eventually.True(() => requested is not null);
        Assert.Single(m.Host.PendingApprovals);

        Assert.True(await m.Host.RespondAsync(request.RequestId, approved: true));
        Assert.Equal(ApprovalOutcome.Approved, await answer);
        Assert.Empty(m.Host.PendingApprovals);
    }

    [Fact]
    public async Task Stop_and_resume_reach_the_servers()
    {
        await using var m = new ManagerHarness();
        await using var channel = new ManagerChannel(new NamedPipeClientTransport(m.PipeName), TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(100));
        channel.Start();
        await Eventually.True(() => m.Host.Servers.Count == 1);

        await m.Host.PauseAsync();
        await Eventually.True(() => channel.IsPaused);
        await m.Host.ResumeAsync();
        await Eventually.True(() => !channel.IsPaused);
    }
}

public class ClientSetupTests
{
    private static ManagerEnvironment Env(string root) => new()
    {
        LocalAppData = Path.Combine(root, "Local"),
        AppData = Path.Combine(root, "Roaming"),
        UserProfile = root,
        AppDirectory = Path.Combine(root, "Local", "DTrackMcp", "current"),
    };

    [Fact]
    public async Task Every_client_side_has_a_setup_prompt_to_copy()
    {
        await using var m = new ManagerHarness();
        var vm = new ClientsViewModel(m.Ctx);
        Assert.Equal(5, vm.Cards.Count);
        foreach (var card in vm.Cards)
        {
            Assert.True(card.HasPrompt);
            Assert.Equal(m.Ctx.Clients.Prompt(card.Kind!.Value), card.Prompt);
            Assert.Equal(ClientSetupService.PromptTarget(card.Kind.Value), card.PromptTarget);
            card.CopyPromptCommand!.Execute(null);
            Assert.Equal(card.Prompt, m.Dialogs.Clipboard);
            Assert.DoesNotContain("odt_", card.Prompt, StringComparison.Ordinal);
        }

        Assert.Contains("claude mcp add --scope user dependency-track", vm.Cards[0].Prompt);
        Assert.Contains("Claude Code", vm.Cards.First(c => c.Kind == ClientKind.ClaudeDesktop).PromptTarget);
    }

    [Fact]
    public void Write_keeps_other_entries_and_backs_up()
    {
        using var dir = new TempDir();
        var setup = new ClientSetupService(Env(dir.Path));
        Directory.CreateDirectory(Path.GetDirectoryName(setup.VsCodeUserConfig)!);
        File.WriteAllText(setup.VsCodeUserConfig, "{\n  // mine\n  \"servers\": {\n    \"other\": { \"type\": \"stdio\", \"command\": \"x\" }\n  }\n}\n");

        var result = setup.WriteVsCode();

        Assert.NotNull(result.BackupPath);
        var text = File.ReadAllText(setup.VsCodeUserConfig);
        Assert.Contains("// mine", text);
        Assert.Contains("\"other\"", text);
        Assert.Contains("\"dependency-track\"", text);
        Assert.True(setup.Detect(ClientKind.VsCode).IsConfigured);
        Assert.DoesNotContain("dtrack.example", text);

        Assert.NotNull(setup.RemoveEntry(ClientKind.VsCode));
        text = File.ReadAllText(setup.VsCodeUserConfig);
        Assert.Contains("\"other\"", text);
        Assert.Contains("// mine", text);
        Assert.False(setup.Detect(ClientKind.VsCode).IsConfigured);
        Assert.Null(setup.RemoveEntry(ClientKind.VsCode));
    }

    [Fact]
    public void Claude_desktop_from_scratch()
    {
        using var dir = new TempDir();
        var setup = new ClientSetupService(Env(dir.Path));
        var result = setup.WriteClaudeDesktop();
        Assert.Null(result.BackupPath);
        Assert.True(setup.Detect(ClientKind.ClaudeDesktop).IsConfigured);
        Assert.Contains("\"dependency-track\"", File.ReadAllText(setup.ClaudeDesktopConfig));
    }

    [Fact]
    public void Broken_config_is_reported_and_not_changed()
    {
        using var dir = new TempDir();
        var setup = new ClientSetupService(Env(dir.Path));
        Directory.CreateDirectory(Path.GetDirectoryName(setup.ClaudeDesktopConfig)!);
        File.WriteAllText(setup.ClaudeDesktopConfig, "{ \"mcpServers\": ");
        Assert.NotNull(setup.Detect(ClientKind.ClaudeDesktop).Problem);
        Assert.Throws<ClientConfigException>(() => setup.WriteClaudeDesktop());
        Assert.Equal("{ \"mcpServers\": ", File.ReadAllText(setup.ClaudeDesktopConfig));
    }

    [Theory]
    [InlineData(@"C:\Users\max\AppData\Local\DTrackMcp\current\dtrack-mcp.exe", "/mnt/c/Users/max/AppData/Local/DTrackMcp/current/dtrack-mcp.exe")]
    [InlineData(@"D:\tools\dtrack-mcp.exe", "/mnt/d/tools/dtrack-mcp.exe")]
    public void Wsl_path(string windows, string wsl) => Assert.Equal(wsl, ClientSetupService.ToWslPath(windows));

    [Fact]
    public void Snippets_and_prompts_hold_no_secret()
    {
        using var dir = new TempDir();
        var setup = new ClientSetupService(Env(dir.Path));
        foreach (var kind in Enum.GetValues<ClientKind>())
        {
            Assert.Contains("dtrack-mcp", setup.Snippet(kind));
            Assert.Contains(ClientSetupService.ServerName, setup.Prompt(kind));
            Assert.DoesNotContain("key\"", setup.Snippet(kind), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("dtrack.example", setup.Prompt(kind));
        }

        Assert.Equal("dependency-track", ClientSetupService.ServerName);
        Assert.StartsWith("claude mcp add --scope user dependency-track -- ", setup.ClaudeCodeCommand);
        Assert.Contains(setup.OpenCodeWslExePath, setup.Snippet(ClientKind.OpenCodeWsl));
    }

    [Theory]
    [InlineData(ClientKind.ClaudeCode, "claude-code")]
    [InlineData(ClientKind.OpenCode, "opencode")]
    [InlineData(ClientKind.ClaudeDesktop, "claude-ai")]
    [InlineData(ClientKind.CopilotCli, "github-copilot-developer")]
    [InlineData(ClientKind.VsCode, "Visual Studio Code")]
    public void Handshake_names_match_their_client(ClientKind kind, string name)
    {
        Assert.True(ClientSetupService.Matches(kind, name));
        // OpenCode reports the same name on Windows and in WSL; the Overview has one row for both.
        Assert.Equal(1, Enum.GetValues<ClientKind>().Count(k => k != ClientKind.OpenCodeWsl && ClientSetupService.Matches(k, name)));
    }

    [Fact]
    public void Remove_from_jsonc_keeps_the_rest_valid()
    {
        const string text = "{\n  \"a\": 1,\n  \"b\": { \"c\": 2, \"d\": 3 }\n}";
        Assert.Equal("{\n  \"b\": { \"c\": 2, \"d\": 3 }\n}", JsoncEditor.RemoveProperty(text, ["a"]));
        Assert.Equal("{\n  \"a\": 1,\n  \"b\": { \"c\": 2 }\n}", JsoncEditor.RemoveProperty(text, ["b", "d"]));
        Assert.Equal("{\n  \"a\": 1,\n  \"b\": { \"d\": 3 }\n}", JsoncEditor.RemoveProperty(text, ["b", "c"]));
        Assert.Equal(text, JsoncEditor.RemoveProperty(text, ["x", "y"]));
    }

    [Fact]
    public void Test_question_asks_about_a_cve_and_the_product()
    {
        Assert.Equal("Test question after the restart: “Which releases are affected by CVE-2021-44228?”", ClientSetupService.TestQuestion(null));
        Assert.Equal("Test question after the restart: “Which releases are affected by CVE-2021-44228?” or “What is new in the latest release of Atlas compared to the one before?”",
            ClientSetupService.TestQuestion("Atlas"));
    }

    [Fact]
    public async Task Clients_page_copy_command_and_status()
    {
        await using var m = new ManagerHarness();
        var vm = new ClientsViewModel(m.Ctx);

        Assert.Equal(["Claude", "GitHub Copilot", "OpenCode"], vm.Tools.Select(t => t.Name));
        Assert.Equal(["Claude Code", "Claude Desktop", "Copilot CLI", "VS Code", "OpenCode"], vm.Cards.Select(c => c.Name));
        Assert.All(vm.Cards, c => Assert.Equal("not set up", c.Status.Text));
        Assert.All(vm.Cards, c => Assert.Contains("latest release of Atlas", c.TestQuestion));

        vm.Cards[0].Actions.Single(a => a.Text == "Copy command").Command.Execute(null);
        Assert.Equal(m.Ctx.Clients.ClaudeCodeCommand, m.Dialogs.Clipboard);
        vm.Cards[1].Actions[0].Command.Execute(null);
        Assert.Equal("set up", vm.Cards[1].Status.Text);

        vm.CopyPathCommand.Execute(null);
        Assert.EndsWith("dtrack-mcp.exe", m.Dialogs.Clipboard);
    }
}

public class OverviewViewModelTests
{
    [Fact]
    public async Task Figures_from_log_and_connection_rows()
    {
        await using var m = new ManagerHarness();
        m.Log("dtrack_find_affected", AuditOutcome.Ok, "OK");
        m.Log("dtrack_get_findings", AuditOutcome.Ok, "OK");
        m.Log("dtrack_get_findings", AuditOutcome.Error, "401 API key rejected");

        var vm = new OverviewViewModel(m.Ctx);

        Assert.Equal(3, vm.CallsToday);
        Assert.Equal("no assessment changed", vm.WritesText);
        Assert.Equal(1, vm.Errors24h);
        Assert.Equal("401 API key rejected", vm.ErrorsHint);
        Assert.Equal("1 · 6 releases", vm.ConnectionsText);
        Assert.Equal("all API keys valid", vm.ConnectionsHint);
        var row = Assert.Single(vm.Connections);
        Assert.Equal(("PROD", "dtrack.example.local", "Dependency-Track 5.2.3", "6"), (row.Name, row.Host, row.Version, row.Releases));
        Assert.Equal(("read · write · policy", StatusLevel.Ok), (row.Rights.Text, row.Rights.Level));
        Assert.Equal("no expiry", row.Expiry.Text);
        Assert.Equal("OK", row.Status.Text);
        Assert.Equal("set up", vm.Clients.Single(c => c.Kind == ClientKind.ClaudeCode).Status.Text);
        Assert.Equal("not set up", vm.Clients.Single(c => c.Kind == ClientKind.VsCode).Status.Text);
        Assert.Equal("running", vm.ServerPill.Text);
    }

    [Fact]
    public async Task Writes_count_changed_assessments_and_hidden_releases_are_not_counted()
    {
        await using var m = new ManagerHarness(configure: c => c.HiddenProjects.Add(FakeDTrack.Alpha));
        m.H.Audit.Append(new AuditRecord
        {
            Time = m.Now,
            Client = "claude-code",
            Tool = "dtrack_copy_analysis",
            Connection = "PROD",
            Outcome = AuditOutcome.Ok,
            Result = "OK",
            IsWrite = true,
            Step = "execute",
            Done = 3,
        });

        var vm = new OverviewViewModel(m.Ctx);

        Assert.Equal("3 assessments changed", vm.WritesText);
        Assert.Equal("3", vm.Connections[0].Releases);
    }

    [Fact]
    public void Rights_pill_from_the_key_permissions()
    {
        static KeyRights R(params string[] p) => new(p, DateTimeOffset.UnixEpoch);
        Assert.Equal("?", OverviewViewModel.RightsPill(null).Text);
        Assert.Equal(("no access", StatusLevel.Error), (OverviewViewModel.RightsPill(R(DtPermissions.ViewVulnerability)).Text, OverviewViewModel.RightsPill(R(DtPermissions.ViewVulnerability)).Level));
        Assert.Equal("portfolio only", OverviewViewModel.RightsPill(R(DtPermissions.ViewPortfolio)).Text);
        var readOnly = OverviewViewModel.RightsPill(R(DtPermissions.ViewPortfolio, DtPermissions.ViewVulnerability, DtPermissions.ViewPolicyViolation));
        Assert.Equal(("read · policy", StatusLevel.Warning), (readOnly.Text, readOnly.Level));
        var coarse = OverviewViewModel.RightsPill(R(DtPermissions.ViewPortfolio, DtPermissions.ViewVulnerability, DtPermissions.ViewPolicyViolation, DtPermissions.VulnerabilityAnalysis));
        Assert.Equal(("read · write · policy", StatusLevel.Ok), (coarse.Text, coarse.Level));
    }

    [Fact]
    public async Task Stop_toggles_and_key_hint()
    {
        await using var m = new ManagerHarness(configure: i => i.KeyExpiresAt = new DateTimeOffset(DateTime.Today.AddDays(3).AddHours(12)));
        var vm = new OverviewViewModel(m.Ctx);
        Assert.Equal("1 API key expires soon", vm.ConnectionsHint);
        Assert.Equal(StatusLevel.Warning, vm.Connections[0].Status.Level);
        Assert.Equal(("in 3 days", StatusLevel.Warning), (vm.Connections[0].Expiry.Text, vm.Connections[0].Expiry.Level));

        await vm.PauseCommand.ExecuteAsync();
        Assert.Equal("Resume", vm.PauseButtonText);
        Assert.True(m.Host.IsPaused);
        await vm.PauseCommand.ExecuteAsync();
        Assert.False(m.Host.IsPaused);
    }
}

public class ConnectionsViewModelTests
{
    [Fact]
    public async Task Key_is_never_shown_only_replaced()
    {
        const string replaced = "odt_REPLACEDfake0123456789abcdef";
        await using var m = new ManagerHarness();
        var vm = new ConnectionsViewModel(m.Ctx);

        Assert.Equal("PROD", vm.Name);
        Assert.Equal("", vm.NewApiKey);
        Assert.DoesNotContain(Fake.ApiKey, vm.KeyPlaceholder);
        Assert.StartsWith("stored", vm.KeyPlaceholder);

        vm.ReplaceKeyCommand.Execute(null);
        Assert.True(vm.ReplacingKey);
        vm.NewApiKey = replaced;
        Assert.True(vm.Save());
        Assert.Equal(replaced, m.H.Store.GetApiKey(m.Stored));
        Assert.Equal("", vm.NewApiKey);
        Assert.False(vm.ReplacingKey);
    }

    [Fact]
    public async Task Plain_http_needs_the_tick()
    {
        await using var m = new ManagerHarness();
        var vm = new ConnectionsViewModel(m.Ctx);
        vm.Url = "http://dtrack.example.local";
        Assert.False(vm.Save());
        Assert.Contains(m.Dialogs.Messages, x => x.Contains("Allow plain HTTP"));
        Assert.NotNull(m.Ctx.Hierarchy.Applied(m.H.Connection.Id));
        vm.AllowHttp = true;
        Assert.True(vm.Save());
        Assert.True(m.Stored.AllowHttp);
    }

    [Fact]
    public async Task Stored_rights_are_listed_per_permission()
    {
        await using var m = new ManagerHarness();
        var vm = new ConnectionsViewModel(m.Ctx);

        Assert.Equal(DtPermissions.Shown, vm.Rights.Select(r => r.Permission));
        Assert.All(vm.Rights, r => Assert.Equal(("yes", StatusLevel.Ok), (r.Granted.Text, r.Granted.Level)));
        Assert.Equal("Policies", vm.Rights.Single(r => r.Permission == DtPermissions.ViewPolicyViolation).Unlocks);
        Assert.StartsWith("Last detected", vm.TestHeadline);
        Assert.Contains(vm.TestLines, l => l is { Label: "Releases visible", Value: "6" });
        Assert.Equal("Dependency-Track 5.2.3 · 6 releases", vm.Items[0].Detail);

        m.H.Store.Update(m.H.Connection.Id, c => c.Rights = null);
        vm.Reload();
        Assert.All(vm.Rights, r => Assert.Equal("?", r.Granted.Text));
    }

    [Fact]
    public async Task Test_shows_version_and_rights_and_applies_the_first_tree()
    {
        await using var m = new ManagerHarness(applyTree: false);
        m.Http = DtHttp.For(m.H.DT, permissions: [DtPermissions.ViewPortfolio, DtPermissions.ViewVulnerability, DtPermissions.VulnerabilityAnalysisUpdate]);
        var vm = new ConnectionsViewModel(m.Ctx);
        Assert.Null(m.Ctx.Hierarchy.Applied(m.H.Connection.Id));

        await vm.TestCommand.ExecuteAsync();

        Assert.Equal(StatusLevel.Ok, vm.TestLevel);
        Assert.StartsWith("Server reachable", vm.TestHeadline);
        Assert.Contains(vm.TestLines, l => l is { Label: "Version", Value: "Dependency-Track 5.2.3", Pill: null });
        Assert.Contains(vm.TestLines, l => l is { Label: "Portfolio access", Value: "full" });
        Assert.Contains(vm.TestLines, l => l is { Label: "Releases visible", Value: "6" });
        var policy = vm.Rights.Single(r => r.Permission == DtPermissions.ViewPolicyViolation);
        Assert.Equal(("no", StatusLevel.Error), (policy.Granted.Text, policy.Granted.Level));
        Assert.Equal(RightValue.No, m.Stored.Rights!.Value(DtPermissions.ViewPolicyViolation));
        Assert.Equal(10, m.Ctx.Hierarchy.Applied(m.H.Connection.Id)!.Projects.Count);
        Assert.Equal("Dependency-Track 5.2.3 · 6 releases", vm.Items[0].Detail);
    }

    [Fact]
    public async Task Test_with_a_changed_tree_points_to_review_and_keeps_the_applied_tree()
    {
        await using var m = new ManagerHarness();
        var dt = m.H.DT;
        dt.Visible = dt.Projects.Select(p => p.Uuid).Where(u => u != FakeDTrack.Atlas).ToHashSet();
        m.Http = DtHttp.For(dt);
        var vm = new ConnectionsViewModel(m.Ctx);

        await vm.TestCommand.ExecuteAsync();

        Assert.Equal(StatusLevel.Ok, vm.TestLevel);
        var access = vm.TestLines.Single(l => l.Label == "Portfolio access");
        Assert.Equal(("limited", StatusLevel.Warning), (access.Value, access.Pill!.Level));
        Assert.Contains(vm.TestLines, l => l is { Label: "Product tree", Value: "1 change(s) since applied" });
        Assert.False(m.Ctx.Hierarchy.TreeOf(m.H.Connection.Id).Find(FakeDTrack.Atlas)!.IsPlaceholder);
        var change = Assert.Single(m.Ctx.Hierarchy.LastScan(m.H.Connection.Id)!.Changes);
        Assert.Equal((HierarchyChangeKind.Removed, FakeDTrack.Atlas), (change.Kind, change.Uuid));
    }

    [Fact]
    public async Task Audit_comment_toggle_is_persisted()
    {
        await using var m = new ManagerHarness();
        var vm = new ConnectionsViewModel(m.Ctx);
        Assert.True(vm.AuditComment);
        Assert.StartsWith("Set by ", vm.AuditExample);
        Assert.Contains("(DTrack MCP)", vm.AuditExample);

        vm.AuditComment = false;
        Assert.True(vm.IsDirty);
        Assert.True(vm.Save());
        Assert.False(m.Stored.AuditComment);
        Assert.False(new ConnectionsViewModel(m.Ctx).AuditComment);
    }

    [Fact]
    public async Task Another_url_forgets_detection_rights_and_tree()
    {
        await using var m = new ManagerHarness();
        var vm = new ConnectionsViewModel(m.Ctx);
        vm.Url = "https://other.example.local";
        Assert.True(vm.Save());

        var stored = m.Stored;
        Assert.Equal("https://other.example.local", stored.Url);
        Assert.Null(stored.Detected);
        Assert.Null(stored.Rights);
        Assert.Null(m.Ctx.Hierarchy.Applied(stored.Id));
        Assert.All(vm.Rights, r => Assert.Equal("?", r.Granted.Text));
    }

    [Fact]
    public async Task Show_tree_opens_tools_for_this_connection()
    {
        await using var m = new ManagerHarness();
        var vm = new ConnectionsViewModel(m.Ctx);
        vm.ShowTreeCommand.Execute(null);
        Assert.Equal(("tools", m.H.Connection.Id), Assert.Single(m.Navigations));
    }

    [Fact]
    public async Task Unsaved_changes_are_asked_before_leaving()
    {
        await using var m = new ManagerHarness();
        var main = new MainViewModel(m.Ctx);
        main.Navigate("connections");
        main.Connections.Url = "https://other.example.local";
        m.Dialogs.SaveAnswer = null;
        Assert.False(main.Navigate("log"));
        Assert.Same(main.Connections, main.Page);
        m.Dialogs.SaveAnswer = false;
        Assert.True(main.Navigate("log"));
        Assert.Equal(Fake.Url, m.Stored.Url);
    }

    [Fact]
    public async Task Remove_deletes_connection_key_and_tree()
    {
        await using var m = new ManagerHarness();
        var vm = new ConnectionsViewModel(m.Ctx);
        vm.RemoveCommand.Execute(null);
        Assert.Contains(m.Dialogs.Messages, x => x.StartsWith("confirm: Remove PROD", StringComparison.Ordinal));
        Assert.Empty(m.H.Store.GetAll());
        Assert.False(File.Exists(m.H.Paths.SecretFile(m.H.Connection.Id)));
        Assert.False(File.Exists(m.H.Paths.HierarchyFile(m.H.Connection.Id)));
        Assert.True(vm.IsEmpty);
    }
}

public class PermissionsViewModelTests
{
    private static PermissionCell Cell(PermissionRow row, ToolGroup group) => row.Cells.Single(c => c.Group == group);

    [Fact]
    public async Task Matrix_rows_follow_the_applied_product_tree()
    {
        await using var m = new ManagerHarness();
        var vm = new PermissionsViewModel(m.Ctx);

        Assert.Equal(["Search", "Findings", "Policies", "Triage read", "Triage write"], vm.ColumnTitles);
        Assert.Equal("System (dtrack_list_connections, ping) is always allowed.", vm.AlwaysAllowedText);
        Assert.Equal(["All connections", "PROD", "Atlas", "Lab Secret 1.0", "Nova"], vm.Rows.Select(r => r.Title));
        Assert.Equal("connection · 5.2.3", vm.Find(null)!.Note);
        Assert.StartsWith("Applied ", vm.ScanText);

        var atlas = vm.Find("Atlas")!;
        Assert.Equal("▸", atlas.ExpanderGlyph);
        atlas.ToggleCommand.Execute(null);
        Assert.Equal(["All connections", "PROD", "Atlas", "Alpha", "Beta", "Lab Secret 1.0", "Nova"], vm.Rows.Select(r => r.Title));
        Assert.Equal(2, vm.Rows.Single(r => r.Title == "Alpha").Depth);

        Assert.Equal("3 releases", vm.Find("Atlas / Alpha")!.Note);
        Assert.Equal("inactive", vm.Find("Atlas / Alpha / Alpha 3.0")!.Note);
        Assert.True(vm.Find("Atlas / Alpha / Alpha 3.2")!.IsLeaf);
        Assert.Null(atlas.Note);

        // Defaults: read groups Allowed, Triage write Blocked; nothing set anywhere.
        Assert.Equal(["Allowed", "Allowed", "Allowed", "Allowed", "Blocked"], vm.Defaults.Cells.Select(c => c.Text));
        Assert.All(vm.AllRows().SelectMany(r => r.Cells), c => Assert.True(c.IsInherited));
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public async Task Cycle_sets_a_mode_that_is_inherited_down_the_tree()
    {
        await using var m = new ManagerHarness();
        var vm = new PermissionsViewModel(m.Ctx);
        var alpha = vm.Find("Atlas / Alpha")!;
        var cell = Cell(alpha, ToolGroup.TriageWrite);
        var leaf = Cell(vm.Find("Atlas / Alpha / Alpha 3.2")!, ToolGroup.TriageWrite);

        Assert.Equal(PermissionMode.Blocked, cell.Mode);
        cell.CycleCommand.Execute(null);
        Assert.Equal(PermissionMode.Allowed, cell.Own);
        cell.CycleCommand.Execute(null);
        Assert.Equal((PermissionMode.Ask, "y", false), (cell.Mode, cell.Tone, cell.IsInherited));
        Assert.Equal("override", alpha.Badge);
        Assert.True(vm.IsDirty);

        Assert.Equal((PermissionMode.Ask, true), (leaf.Mode, leaf.IsInherited));
        Assert.Equal(PermissionMode.Blocked, Cell(vm.Find("Atlas")!, ToolGroup.TriageWrite).Mode);
        Assert.Equal(PermissionMode.Blocked, Cell(vm.Find("Atlas / Beta / Beta 1.0")!, ToolGroup.TriageWrite).Mode);
        Assert.Null(leaf.Effective);

        cell.CycleCommand.Execute(null);
        Assert.Equal((PermissionMode.Blocked, "r"), (cell.Mode, cell.Tone));
        cell.CycleCommand.Execute(null);
        Assert.Null(cell.Own);
        Assert.Equal(PermissionMode.Blocked, leaf.Mode);
        Assert.Null(alpha.Badge);

        cell.SetCommand.Execute("Ask");
        Assert.True(alpha.ResetCommand.CanExecute(null));
        alpha.ResetCommand.Execute(null);
        Assert.True(cell.IsInherited);
        Assert.False(alpha.HasOverride);
    }

    [Fact]
    public async Task Defaults_and_connection_levels_pass_down()
    {
        await using var m = new ManagerHarness();
        var vm = new PermissionsViewModel(m.Ctx);
        var connection = vm.Find(null)!;
        var gamma = vm.Find("Nova / Gamma 2.0")!;

        Cell(vm.Defaults, ToolGroup.Findings).SetCommand.Execute("Blocked");
        Assert.Equal((PermissionMode.Blocked, true), (Cell(connection, ToolGroup.Findings).Mode, Cell(connection, ToolGroup.Findings).IsInherited));
        Assert.Equal(PermissionMode.Blocked, Cell(gamma, ToolGroup.Findings).Mode);
        Assert.False(vm.Defaults.HasOverride);

        Cell(connection, ToolGroup.Findings).SetCommand.Execute("Ask");
        Assert.Equal(PermissionMode.Ask, Cell(gamma, ToolGroup.Findings).Mode);
        Assert.Equal(PermissionMode.Blocked, Cell(vm.Defaults, ToolGroup.Findings).Mode);
        Assert.Null(connection.Badge);

        Assert.True(vm.Save());
        var saved = m.H.Permissions.Get();
        Assert.Equal(PermissionMode.Blocked, saved.Groups[ToolGroup.Findings]);
        Assert.Equal(PermissionMode.Ask, saved.Connections[m.H.Connection.Id].Groups[ToolGroup.Findings]);

        Cell(vm.Defaults, ToolGroup.Findings).CycleCommand.Execute(null);
        Assert.Null(Cell(vm.Defaults, ToolGroup.Findings).Own);
        Assert.Equal(PermissionMode.Allowed, Cell(vm.Defaults, ToolGroup.Findings).Mode);
    }

    [Fact]
    public async Task Save_writes_permissions_hidden_projects_and_max_findings()
    {
        await using var m = new ManagerHarness();
        var id = m.H.Connection.Id;
        var vm = new PermissionsViewModel(m.Ctx);
        Cell(vm.Find("Atlas / Alpha")!, ToolGroup.TriageWrite).SetCommand.Execute("Ask");

        var nova = vm.Find("Nova")!;
        Assert.False(vm.Find(null)!.HideCommand.CanExecute(null));
        Assert.True(nova.HideCommand.CanExecute(null));
        nova.HideCommand.Execute(null);
        var gamma = vm.Find("Nova / Gamma 2.0")!;
        Assert.True(nova.IsHiddenHere);
        Assert.Equal((true, false), (gamma.IsHidden, gamma.IsHiddenHere));
        Assert.Equal(("hidden", StatusLevel.Error), (gamma.Rights!.Text, gamma.Rights.Level));
        Assert.Equal("Blocked · not visible", Cell(gamma, ToolGroup.Search).Effective);
        Assert.Null(Cell(vm.Find("Lab Secret 1.0")!, ToolGroup.Search).Effective);
        Assert.Empty(m.Stored.HiddenProjects);

        vm.MaxWriteFindings = 250;
        Assert.True(vm.Save());
        Assert.False(vm.IsDirty);

        var saved = m.H.Permissions.Get().Projects[PermissionSettings.ProjectKey(id, FakeDTrack.Alpha)];
        Assert.Equal(PermissionMode.Ask, saved.Groups[ToolGroup.TriageWrite]);
        Assert.Equal("Atlas / Alpha", saved.Label);
        Assert.Equal([FakeDTrack.Nova], m.Stored.HiddenProjects);
        Assert.Equal(250, ServerSettings.Load(m.H.Paths).MaxWriteFindings);
        Assert.Equal(250, m.Ctx.Settings.MaxWriteFindings);

        // The server sees the same: Gamma is refused, Alpha 3.2 asks.
        var tree = m.Ctx.Hierarchy.TreeOf(id);
        var settings = m.H.Permissions.Get();
        var findings = ToolCatalog.Find("dtrack_get_findings")!;
        Assert.Equal(PermissionBlockKind.NotVisible, PermissionEvaluator.Evaluate(findings, m.Stored, ProjectScope.From(tree, FakeDTrack.Gamma20), settings).Kind);
        Assert.Equal(PermissionMode.Ask, PermissionEvaluator.Evaluate(ToolCatalog.Find("dtrack_set_analysis")!, m.Stored, ProjectScope.From(tree, FakeDTrack.Alpha32), settings).Mode);

        // After the reload the page shows what was saved.
        Assert.True(vm.Find("Nova")!.IsHiddenHere);
        Assert.Equal(PermissionMode.Ask, Cell(vm.Find("Atlas / Alpha")!, ToolGroup.TriageWrite).Own);
        Assert.Equal(250, vm.MaxWriteFindings);

        vm.Find("Nova")!.HideCommand.Execute(null);
        Assert.True(vm.Save());
        Assert.Empty(m.Stored.HiddenProjects);
    }

    [Fact]
    public async Task Rights_pill_and_effective_follow_the_key()
    {
        await using var m = new ManagerHarness(configure: c => c.Rights = new KeyRights([DtPermissions.ViewPortfolio, DtPermissions.ViewVulnerability], DateTimeOffset.UnixEpoch));
        var vm = new PermissionsViewModel(m.Ctx);
        var leaf = vm.Find("Atlas / Alpha / Alpha 3.2")!;

        Assert.Equal(("read | write: no, policy: no", StatusLevel.Warning), (leaf.Rights!.Text, leaf.Rights.Level));
        Assert.Equal("read | write: no, policy: no", vm.Find(null)!.Rights!.Text);
        Assert.Null(vm.Defaults.Rights);
        Assert.Equal("Blocked · no right", Cell(leaf, ToolGroup.Policies).Effective);
        Assert.Equal("Blocked · no right", Cell(leaf, ToolGroup.TriageWrite).Effective);
        Assert.Null(Cell(leaf, ToolGroup.Search).Effective);
        Assert.Null(Cell(vm.Find(null)!, ToolGroup.Policies).Effective);
        Assert.Contains("Effective: Blocked · no right", Cell(leaf, ToolGroup.Policies).Tooltip);

        m.H.Store.Update(m.H.Connection.Id, c => c.Rights = new KeyRights(FakeDTrack.AllRights, DateTimeOffset.UnixEpoch));
        vm.Reload();
        leaf = vm.Find("Atlas / Alpha / Alpha 3.2")!;
        Assert.Equal(("read · write · policy", StatusLevel.Ok), (leaf.Rights!.Text, leaf.Rights.Level));
        Assert.Null(Cell(leaf, ToolGroup.Policies).Effective);

        m.H.Store.Update(m.H.Connection.Id, c => c.Rights = new KeyRights([DtPermissions.ViewVulnerability], DateTimeOffset.UnixEpoch));
        vm.Reload();
        Assert.Equal(("no access", StatusLevel.Error), (vm.Find("Atlas / Alpha / Alpha 3.2")!.Rights!.Text, vm.Find("Atlas / Alpha / Alpha 3.2")!.Rights!.Level));

        m.H.Store.Update(m.H.Connection.Id, c => c.Rights = null);
        vm.Reload();
        Assert.Equal("?", vm.Find("Atlas / Alpha / Alpha 3.2")!.Rights!.Text);
    }

    [Fact]
    public async Task Placeholder_rows_for_parents_the_key_cannot_see_pass_settings_down()
    {
        await using var m = new ManagerHarness();
        var visible = m.H.DT.Projects.Where(p => p.Uuid != FakeDTrack.Atlas).ToList();
        m.Ctx.Hierarchy.ApplyTree(m.H.Connection.Id, DTrackSession.BuildTree(visible));
        var vm = new PermissionsViewModel(m.Ctx);

        var placeholder = vm.Find(FakeDTrack.Atlas)!;
        Assert.Contains(placeholder, vm.Rows);
        Assert.True(placeholder.IsPlaceholder);
        Assert.False(placeholder.IsLeaf);
        Assert.Equal(("(not visible)", "not visible · placeholder"), (placeholder.Title, placeholder.Note));
        Assert.Equal(("n/a", (StatusLevel?)null), (placeholder.Rights!.Text, placeholder.Rights.Level));
        Assert.False(placeholder.HideCommand.CanExecute(null));
        Assert.Equal(["Alpha", "Beta"], placeholder.Children.Select(c => c.Title));

        Cell(placeholder, ToolGroup.TriageWrite).SetCommand.Execute("Ask");
        Assert.Equal(PermissionMode.Ask, Cell(vm.Find("Alpha 3.1")!, ToolGroup.TriageWrite).Mode);
        Assert.Equal(PermissionMode.Blocked, Cell(vm.Find("Gamma 2.0")!, ToolGroup.TriageWrite).Mode);
    }

    [Fact]
    public async Task Rescan_lists_changes_and_apply_uses_them()
    {
        const string alpha33 = "0b000000-0000-4000-8000-000000000033";
        await using var m = new ManagerHarness();
        var vm = new PermissionsViewModel(m.Ctx);
        Assert.Empty(vm.Changes);
        Assert.False(vm.ApplyCommand.CanExecute(null));

        m.H.DT.Projects.Add(new DtProject(alpha33, "Alpha", "3.3", FakeDTrack.Alpha, true, false, null, [], null));
        m.Http = DtHttp.For(m.H.DT);
        await vm.RescanCommand.ExecuteAsync();

        var change = Assert.Single(vm.Changes);
        Assert.Equal(("new", "Atlas / Alpha / Alpha 3.3"), (change.Kind, change.Text));
        Assert.EndsWith("1 change(s) found – Apply to use them", vm.ScanText);
        Assert.True(vm.ApplyCommand.CanExecute(null));
        Assert.Null(vm.Find(alpha33));

        vm.ApplyCommand.Execute(null);
        Assert.Empty(vm.Changes);
        Assert.Equal("Atlas / Alpha / Alpha 3.3", m.Ctx.Hierarchy.TreeOf(m.H.Connection.Id).PathOf(alpha33));
        Assert.NotNull(vm.Find(alpha33));
        Assert.Equal("4 releases", vm.Find("Atlas / Alpha")!.Note);

        m.Http = new FakeHttp();
        await vm.RescanCommand.ExecuteAsync();
        Assert.Contains(m.Dialogs.Messages, x => x.StartsWith("error: ", StringComparison.Ordinal));
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task First_rescan_applies_the_tree_at_once()
    {
        await using var m = new ManagerHarness(applyTree: false);
        var vm = new PermissionsViewModel(m.Ctx);
        Assert.Equal("Product tree not loaded yet – Rescan reads it from Dependency-Track.", vm.ScanText);
        Assert.Equal(["All connections", "PROD"], vm.Rows.Select(r => r.Title));

        await vm.RescanCommand.ExecuteAsync();

        Assert.NotNull(m.Ctx.Hierarchy.Applied(m.H.Connection.Id));
        Assert.Empty(vm.Changes);
        Assert.Equal(["All connections", "PROD", "Atlas", "Lab Secret 1.0", "Nova"], vm.Rows.Select(r => r.Title));
    }

    [Fact]
    public async Task Tool_rows_override_their_group()
    {
        await using var m = new ManagerHarness();
        var vm = new PermissionsViewModel(m.Ctx);

        Assert.Equal(12, vm.Tools.Count);
        Assert.DoesNotContain(vm.Tools, t => t.Name is "ping" or "dtrack_list_connections");
        var set = vm.Tools.Single(t => t.Name == "dtrack_set_analysis");
        Assert.Equal((PermissionMode.Blocked, true, "Triage write"), (set.Mode, set.IsInherited, set.GroupText));

        var findings = vm.Tools.Single(t => t.Name == "dtrack_get_findings");
        findings.CycleCommand.Execute(null);
        findings.CycleCommand.Execute(null);
        Assert.Equal((PermissionMode.Ask, "y", false), (findings.Mode, findings.Tone, findings.IsInherited));
        Cell(vm.Defaults, ToolGroup.Findings).SetCommand.Execute("Blocked");
        Assert.Equal(PermissionMode.Ask, findings.Mode);
        Assert.Equal(PermissionMode.Blocked, vm.Tools.Single(t => t.Name == "dtrack_diff_findings").Mode);

        Assert.True(vm.Save());
        var saved = m.H.Permissions.Get();
        Assert.Equal(PermissionMode.Ask, saved.Tools["dtrack_get_findings"]);
        Assert.Equal(PermissionMode.Blocked, saved.Groups[ToolGroup.Findings]);
    }

    [Fact]
    public async Task Unsaved_permissions_are_asked_before_leaving()
    {
        await using var m = new ManagerHarness();
        var main = new MainViewModel(m.Ctx);
        main.Navigate("tools");
        Cell(main.Permissions.Defaults, ToolGroup.Search).CycleCommand.Execute(null);
        Assert.True(main.Permissions.IsDirty);

        m.Dialogs.SaveAnswer = null;
        Assert.False(main.Navigate("log"));
        Assert.Same(main.Permissions, main.Page);
        Assert.Contains("ask: Save changed permissions?", m.Dialogs.Messages);

        m.Dialogs.SaveAnswer = false;
        Assert.True(main.Navigate("log"));
        Assert.False(main.Permissions.IsDirty);
        Assert.Empty(m.H.Permissions.Get().Groups);
    }
}

public class LogViewModelTests
{
    [Fact]
    public async Task Filters_summary_and_pending_collapse()
    {
        await using var m = new ManagerHarness();
        var now = m.Now;
        m.Log("dtrack_get_findings", AuditOutcome.Ok, "OK", at: now.AddMinutes(-5), findings: 4812);
        m.Log("dtrack_set_analysis", AuditOutcome.Pending, "waiting for approval", at: now.AddMinutes(-3), requestId: "r1");
        m.Log("dtrack_set_analysis", AuditOutcome.Denied, "denied", at: now.AddMinutes(-2), requestId: "r1");
        m.Log("dtrack_find_affected", AuditOutcome.Error, "401 API key rejected", client: "opencode", at: now.AddMinutes(-1));
        m.Log("dtrack_get_findings", AuditOutcome.Ok, "OK", at: now.AddDays(-3));

        var vm = new LogViewModel(m.Ctx);
        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal("3 calls · avg. 0.4 s", vm.Summary);
        Assert.Equal(("OK", StatusLevel.Ok), (vm.Rows[^1].Result.Text, vm.Rows[^1].Result.Level));
        Assert.Equal("4 812", vm.Rows[^1].Findings);
        Assert.Equal("PROD · Atlas / Alpha / Alpha 3.2", vm.Rows[0].Scope);
        Assert.Equal(("denied", "–"), (vm.Rows[1].Result.Text, vm.Rows[1].Duration));
        Assert.Null(vm.SelectedJob);

        vm.Period = "7 days";
        Assert.Equal(4, vm.Rows.Count);
        vm.ResultFilter = "Denied / blocked";
        Assert.Equal("denied", Assert.Single(vm.Rows).Result.Text);
        vm.ResultFilter = LogViewModel.AllResults;
        vm.ClientFilter = "opencode";
        Assert.Single(vm.Rows);
        Assert.Contains("claude-code", vm.ClientFilters);
        Assert.Contains("PROD", vm.ConnectionFilters);
    }

    /// <summary>Copies the analysis of Alpha 3.1 to Alpha 3.0 and 3.2 (3.2 skipped) as job j-0419, with its audit records.</summary>
    private static Jobs.WriteJob CopyJob(ManagerHarness m)
    {
        var job = new Jobs.WriteJob
        {
            JobId = "j-0419",
            Time = m.Now.AddMinutes(-5),
            Client = "Claude Code",
            User = "Max Muster",
            Tool = "dtrack_copy_analysis",
            ConnectionId = m.H.Connection.Id,
            Connection = "PROD",
            Summary = "copy ‹not affected› for CVE-2021-44832 to 2 versions of Alpha",
            PreviewId = "p-1a2b3c4d",
            Findings =
            [
                new Jobs.JobFinding("k1", "Atlas / Alpha / Alpha 3.0", FakeDTrack.Log4j44832, "log4j-core", "done", null, "EXPLOITABLE", "NOT_AFFECTED"),
                new Jobs.JobFinding("k2", "Atlas / Alpha / Alpha 3.2", FakeDTrack.Log4j44832, "log4j-core", "skipped", "changed since the dry run"),
                new Jobs.JobFinding("k3", "Atlas / Alpha / Alpha 3.1", FakeDTrack.Log4j44832, "log4j-core", "done", null, "IN_TRIAGE", "NOT_AFFECTED"),
            ],
        };
        new Jobs.JobStore(m.H.Paths).Save(job);
        m.H.Audit.Append(new AuditRecord { Time = job.Time.AddMinutes(-1), Client = "Claude Code", Tool = job.Tool, Connection = "PROD", Project = "Atlas / Alpha", Outcome = AuditOutcome.Ok, Result = "OK", Step = "dry run", PreviewId = job.PreviewId, Findings = 3 });
        m.H.Audit.Append(new AuditRecord { Time = job.Time, Client = "Claude Code", Tool = job.Tool, Connection = "PROD", Project = "Atlas / Alpha", Outcome = AuditOutcome.Ok, Result = "OK", Step = "execute", PreviewId = job.PreviewId, JobId = job.JobId, RequestId = "r-1", IsWrite = true, Findings = 3, Done = 2, Skipped = 1, Failed = 0 });
        return job;
    }

    [Fact]
    public async Task Write_jobs_filter_and_details_show_result_per_finding()
    {
        await using var m = new ManagerHarness();
        CopyJob(m);
        m.Log("dtrack_get_findings", AuditOutcome.Ok, "OK");

        var vm = new LogViewModel(m.Ctx);
        Assert.Equal(3, vm.Rows.Count);
        vm.ResultFilter = LogViewModel.WriteJobs;
        Assert.Equal(2, vm.Rows.Count);

        vm.SelectedRow = vm.Rows.First(r => r.JobId == "j-0419");
        var job = Assert.IsType<JobDetails>(vm.SelectedJob);
        Assert.True(vm.HasSelectedJob);
        Assert.Equal("copy ‹not affected› for CVE-2021-44832 to 2 versions of Alpha · job j-0419", job.Title);
        Assert.Contains(job.Details, d => d.Label == "Job" && d.Value.StartsWith("j-0419 · dtrack_copy_analysis · ", StringComparison.Ordinal));
        Assert.Contains(job.Details, d => d is { Label: "By", Value: "Max Muster via Claude Code" });
        Assert.Contains(job.Details, d => d is { Label: "Connection", Value: "PROD" });
        Assert.Contains(job.Details, d => d.Label == "Preview" && d.Value.StartsWith("p-1a2b3c4d · dry run ", StringComparison.Ordinal));
        Assert.Contains(job.Details, d => d is { Label: "Approval", Value: "asked · allowed" });
        Assert.Contains(job.Details, d => d is { Label: "Result", Value: "2 done, 1 skipped, 0 failed" });

        Assert.Equal(new JobFindingRow("Atlas / Alpha / Alpha 3.2", FakeDTrack.Log4j44832, "log4j-core", "", new Pill("skipped", StatusLevel.Warning), "changed since the dry run"), job.Findings[0]);
        Assert.Equal(new JobFindingRow("Atlas / Alpha / Alpha 3.0", FakeDTrack.Log4j44832, "log4j-core", "EXPLOITABLE → NOT_AFFECTED", new Pill("done", StatusLevel.Ok), ""), job.Findings[1]);
        Assert.Equal("Atlas / Alpha / Alpha 3.1", job.Findings[2].Project);

        vm.SelectedRow = vm.Rows.First(r => r.JobId is null);
        Assert.Null(vm.SelectedJob);
    }

    [Fact]
    public void Single_finding_job_without_preview_or_approval()
    {
        var job = new Jobs.WriteJob
        {
            JobId = "j-0001",
            Tool = "dtrack_set_analysis",
            Client = "Claude Code",
            Connection = "PROD",
            Findings = [new Jobs.JobFinding("k1", "Atlas / Alpha / Alpha 3.2", FakeDTrack.Jackson, "jackson-databind", "failed", "403 – the API key needs VULNERABILITY_ANALYSIS_UPDATE.", "NOT_SET", "NOT_AFFECTED")],
        };
        var details = LogViewModel.Details(job, []);

        Assert.Equal("dtrack_set_analysis · job j-0001", details.Title);
        Assert.Contains(details.Details, d => d is { Label: "Preview", Value: "none (single finding)" });
        Assert.Contains(details.Details, d => d is { Label: "Approval", Value: "not asked (Allowed)" });
        Assert.Contains(details.Details, d => d is { Label: "By", Value: "? via Claude Code" });
        Assert.Contains(details.Details, d => d is { Label: "Result", Value: "0 done, 0 skipped, 1 failed" });
        var row = Assert.Single(details.Findings);
        Assert.Equal(("NOT_SET → NOT_AFFECTED", "failed", StatusLevel.Error), (row.Change, row.Result.Text, row.Result.Level));
    }

    [Fact]
    public async Task Export_writes_the_filtered_rows()
    {
        await using var m = new ManagerHarness();
        m.Log("dtrack_get_findings", AuditOutcome.Ok, "OK");
        m.Dialogs.SavePath = Path.Combine(m.H.Paths.Root, "export.csv");
        var vm = new LogViewModel(m.Ctx);

        vm.ExportCommand.Execute(null);

        Assert.Contains("dtrack_get_findings", File.ReadAllText(m.Dialogs.SavePath));
        Assert.Contains(m.Dialogs.Messages, x => x.StartsWith("info: 1 entries exported", StringComparison.Ordinal));
    }
}

public class SetupWizardTests
{
    private const string NewKey = "odt_WIZARDfake0123456789abcdef";
    private const string NewUrl = "https://dtrack-test.example.local";

    private static SetupWizardViewModel NewWizard(ManagerHarness m)
    {
        var w = new SetupWizardViewModel(m.Ctx);
        w.StartNew();
        w.Url = NewUrl;
        w.ApiKey = NewKey;
        return w;
    }

    private static async Task<SetupWizardViewModel> AtProducts(ManagerHarness m)
    {
        var w = NewWizard(m);
        await w.TestCommand.ExecuteAsync();
        w.NextCommand.Execute(null);
        return w;
    }

    [Fact]
    public async Task Next_needs_a_passed_test()
    {
        await using var m = new ManagerHarness();
        var w = new SetupWizardViewModel(m.Ctx);
        w.StartNew();
        Assert.Equal("Set up a new connection", w.Title);
        Assert.Equal(["Connection", "Products", "Summary"], w.Steps.Select(s => s.Title));
        Assert.True(w.Steps[0].IsCurrent);
        w.Url = NewUrl;
        Assert.Equal("DTRACK-TEST", w.Name);
        w.ApiKey = NewKey;
        Assert.True(w.IsConnectionStep);
        Assert.False(w.CanGoNext);

        await w.TestCommand.ExecuteAsync();
        Assert.True(w.TestPassed, w.TestText);
        Assert.True(w.CanGoNext);
        Assert.Equal("Connection test passed · Dependency-Track 5.2.3 · 6 releases visible", w.TestText);
        Assert.Equal(DtPermissions.Shown, w.Rights.Select(r => r.Permission));
        Assert.All(w.Rights, r => Assert.Equal("yes", r.Granted.Text));
        Assert.All(m.Http.Requests, r => Assert.StartsWith(NewUrl + "/", r.Url, StringComparison.Ordinal));
        Assert.Null(m.H.Store.Find("DTRACK-TEST"));

        w.ApiKey = NewKey + "x";
        Assert.False(w.CanGoNext);
        Assert.False(w.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task Duplicate_name_and_missing_key_are_refused_before_testing()
    {
        await using var m = new ManagerHarness();
        var w = new SetupWizardViewModel(m.Ctx);
        w.StartNew();
        w.Url = Fake.Url;
        w.Name = "prod";
        await w.TestCommand.ExecuteAsync();
        Assert.Equal(("Enter the API key.", StatusLevel.Error), (w.TestText, w.TestLevel));

        w.ApiKey = "x";
        await w.TestCommand.ExecuteAsync();
        Assert.Equal(StatusLevel.Error, w.TestLevel);
        Assert.Contains("already exists", w.TestText);
        Assert.Empty(m.Http.Requests);
        Assert.False(w.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task Products_step_shows_the_discovery_table()
    {
        await using var m = new ManagerHarness();
        var w = await AtProducts(m);

        Assert.True(w.IsProductsStep);
        Assert.Equal("Select products", w.StepTitle);
        Assert.Equal("dtrack-test.example.local · 3 products, 6 releases visible to this API key · rights checked 12:00", w.DiscoverySummary);
        Assert.Equal(["Atlas", "Lab Secret 1.0", "Nova"], w.Rows.Select(r => r.Name));
        Assert.Equal(["4 releases", "1 release", "1 release"], w.Rows.Select(r => r.Detail));
        Assert.All(w.Rows, r => Assert.True(r.IsSelected));
        Assert.All(w.Rows, r => Assert.Equal("new", r.Status.Text));
        Assert.Equal(["Search", "Findings", "Policies", "Triage read", "Triage write"], w.Rows[0].Rights.Select(r => r.Title));
        Assert.All(w.Rows[0].Rights, r => Assert.Equal("yes", r.Pill.Text));
        Assert.Equal(["All products (3)", "New only (3)", "Already set up (0)"], w.Filters.Select(f => f.Text));
        Assert.Equal(SetupWizardViewModel.DefaultsHint, w.DefaultsHintText);
        Assert.Contains("VULNERABILITY_ANALYSIS_UPDATE", w.RightsFootnoteText);

        foreach (var r in w.Rows)
        {
            r.IsSelected = false;
        }

        Assert.Equal("Continue to summary", w.NextText);
        w.SelectAllCommand.Execute(null);
        Assert.Equal(3, w.SelectedCount);
        Assert.Equal("Next", w.NextText);
    }

    [Fact]
    public async Task Parent_the_key_cannot_see_is_a_placeholder_row_that_cannot_be_selected()
    {
        await using var m = new ManagerHarness();
        m.H.DT.Visible = m.H.DT.Projects.Select(p => p.Uuid).Where(u => u != FakeDTrack.Atlas).ToHashSet();
        m.Http = DtHttp.For(m.H.DT);
        var w = await AtProducts(m);

        var placeholder = w.Rows.Single(r => r.Key == FakeDTrack.Atlas);
        // The test server does not report the parent name: the tree names it "(not visible)".
        Assert.Equal(("(not visible)", "not visible · placeholder"), (placeholder.Name, placeholder.Detail));
        Assert.False(placeholder.CanSelect);
        Assert.False(placeholder.IsSelected);
        placeholder.IsSelected = true;
        Assert.False(placeholder.IsSelected);
        Assert.All(placeholder.Rights, r => Assert.Equal("n/a", r.Pill.Text));

        w.NextCommand.Execute(null);
        Assert.DoesNotContain(w.Setups, s => s.Key == FakeDTrack.Atlas);
        w.SkipRestCommand.Execute(null);
        w.ApplyCommand.Execute(null);
        Assert.Empty(m.H.Store.Find("DTRACK-TEST")!.HiddenProjects);
    }

    [Fact]
    public async Task Full_run_sets_up_selected_products_with_per_product_modes()
    {
        await using var m = new ManagerHarness();
        var w = await AtProducts(m);
        w.Rows.Single(r => r.Key == FakeDTrack.Nova).IsSelected = false;
        Assert.Equal(2, w.SelectedCount);

        w.NextCommand.Execute(null);
        Assert.True(w.IsProductStep);
        Assert.Equal("Product 1 of 2 · Atlas", w.StepTitle);
        Assert.Equal(["Connection", "Products", "Atlas", "Lab Secret 1.0", "Summary"], w.Steps.Select(s => s.Title));
        var atlas = w.CurrentSetup!;
        Assert.Equal(GroupRights.Groups, atlas.Groups.Select(g => g.Group));
        Assert.All(atlas.Groups.Where(g => g.Group != ToolGroup.TriageWrite), g => Assert.True(g.IsAllowed));
        var write = atlas.Groups.Single(g => g.Group == ToolGroup.TriageWrite);
        Assert.True(write.IsBlocked);
        Assert.False(write.IsLocked);
        write.IsAsk = true;
        Assert.Equal("Triage write: Ask", atlas.ModesSummary);

        w.NextCommand.Execute(null);
        Assert.Equal("Product 2 of 2 · Lab Secret 1.0", w.StepTitle);
        Assert.Equal("Default", w.CurrentSetup!.ModesSummary);

        w.NextCommand.Execute(null);
        Assert.True(w.IsSummaryStep);
        Assert.Equal("Apply (2 products)", w.ApplyText);
        Assert.Equal("Nova", w.HiddenText);
        Assert.Equal("1 mode changed", w.ChangedModesText);
        Assert.Equal("DTRACK-TEST · https://dtrack-test.example.local", w.ConnectionText);
        Assert.Null(m.H.Store.Find("DTRACK-TEST"));

        w.ApplyCommand.Execute(null);
        var saved = m.H.Store.Find("DTRACK-TEST")!;
        Assert.Equal([FakeDTrack.Nova], saved.HiddenProjects);
        Assert.Equal(NewKey, m.H.Store.GetApiKey(saved));
        Assert.Equal("", w.ApiKey);
        Assert.False(saved.IsDefault);
        Assert.Equal("5.2.3", saved.Detected!.Version);
        Assert.Equal(FakeDTrack.AllRights, saved.Rights!.Permissions);
        Assert.Equal(10, m.Ctx.Hierarchy.Applied(saved.Id)!.Projects.Count);

        // Only the changed mode was stored, on the product node, labelled with its path.
        var s = m.H.Permissions.Get();
        var modes = s.Projects[PermissionSettings.ProjectKey(saved.Id, FakeDTrack.Atlas)];
        Assert.Equal(new Dictionary<ToolGroup, PermissionMode> { [ToolGroup.TriageWrite] = PermissionMode.Ask }, modes.Groups);
        Assert.Equal("Atlas", modes.Label);
        Assert.False(s.Projects.ContainsKey(PermissionSettings.ProjectKey(saved.Id, FakeDTrack.Secret)));
        Assert.Equal(("connections", saved.Id), m.Navigations[^1]);
        Assert.Contains(m.Dialogs.Messages, x => x.StartsWith("info: 2 product(s) set up for “DTRACK-TEST”", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Key_without_a_right_locks_the_group_with_the_reason()
    {
        await using var m = new ManagerHarness();
        m.Http = DtHttp.For(m.H.DT, permissions: ["VIEW_PORTFOLIO", "VIEW_VULNERABILITY"]);
        var w = await AtProducts(m);
        Assert.Equal(["yes", "yes", "no", "yes", "no"], w.Rows[0].Rights.Select(r => r.Pill.Text));

        w.NextCommand.Execute(null);
        var policies = w.CurrentSetup!.Groups.Single(g => g.Group == ToolGroup.Policies);
        Assert.Equal("key lacks VIEW_POLICY_VIOLATION", policies.LockReason);
        Assert.True(policies.IsBlocked);
        policies.IsAllowed = true;
        Assert.True(policies.IsBlocked);
        Assert.False(policies.IsChanged);
        Assert.Equal("key lacks VULNERABILITY_ANALYSIS_UPDATE", w.CurrentSetup.Groups.Single(g => g.Group == ToolGroup.TriageWrite).LockReason);
        Assert.Null(w.CurrentSetup.Groups.Single(g => g.Group == ToolGroup.Findings).LockReason);
    }

    [Fact]
    public async Task Back_keeps_choices()
    {
        await using var m = new ManagerHarness();
        var w = await AtProducts(m);
        w.NextCommand.Execute(null);
        w.CurrentSetup!.Groups.Single(g => g.Group == ToolGroup.Findings).IsAsk = true;
        w.NextCommand.Execute(null);
        w.CurrentSetup!.Groups.Single(g => g.Group == ToolGroup.Search).IsBlocked = true;
        w.BackCommand.Execute(null);
        Assert.True(w.CurrentSetup!.Groups.Single(g => g.Group == ToolGroup.Findings).IsAsk);
        w.BackCommand.Execute(null);
        Assert.True(w.IsProductsStep);
        w.NextCommand.Execute(null);
        Assert.True(w.CurrentSetup!.Groups.Single(g => g.Group == ToolGroup.Findings).IsAsk);
        w.NextCommand.Execute(null);
        Assert.True(w.CurrentSetup!.Groups.Single(g => g.Group == ToolGroup.Search).IsBlocked);
        w.BackCommand.Execute(null);
        w.BackCommand.Execute(null);
        w.BackCommand.Execute(null);
        Assert.True(w.IsConnectionStep);
        Assert.True(w.TestPassed);
    }

    [Fact]
    public async Task Skip_the_rest_keeps_defaults_that_follow_later_global_changes()
    {
        await using var m = new ManagerHarness();
        var w = await AtProducts(m);
        w.NextCommand.Execute(null);
        w.SkipRestCommand.Execute(null);
        Assert.True(w.IsSummaryStep);
        Assert.Equal("Apply (3 products)", w.ApplyText);
        Assert.Equal("none", w.HiddenText);
        w.ApplyCommand.Execute(null);

        var saved = m.H.Store.Find("DTRACK-TEST")!;
        Assert.Empty(m.H.Permissions.Get().ProjectsOf(saved.Id));
        m.H.Permissions.Update(s => s.Groups[ToolGroup.Findings] = PermissionMode.Ask);
        var chain = ProjectScope.From(m.Ctx.Hierarchy.TreeOf(saved.Id), FakeDTrack.Atlas).Chain;
        Assert.Equal(PermissionMode.Ask, PermissionEvaluator.ResolveGroup(m.H.Permissions.Get(), ToolGroup.Findings, saved.Id, chain).Mode);
    }

    [Fact]
    public async Task Existing_connection_starts_at_products_and_marks_configured()
    {
        await using var m = new ManagerHarness(configure: c => c.HiddenProjects = [FakeDTrack.Secret]);
        var prod = m.H.Store.Find("PROD")!;
        var w = new SetupWizardViewModel(m.Ctx);
        await w.StartForConnectionAsync(prod.Id);

        Assert.True(w.IsProductsStep);
        Assert.Equal("Discover products · PROD", w.Title);
        Assert.DoesNotContain(w.Steps, s => s.Title == "Connection");
        Assert.False(w.CanGoBack);
        var atlas = w.Rows.Single(r => r.Key == FakeDTrack.Atlas);
        Assert.True(atlas.IsConfigured);
        Assert.False(atlas.CanSelect);
        Assert.Equal("already set up", atlas.Status.Text);
        var secret = w.Rows.Single(r => r.Key == FakeDTrack.Secret);
        Assert.Equal(("new", true), (secret.Status.Text, secret.IsSelected));
        Assert.Equal(["All products (3)", "New only (1)", "Already set up (2)"], w.Filters.Select(f => f.Text));
        w.Filter = SetupWizardViewModel.FilterNew;
        Assert.Equal(["Lab Secret 1.0"], w.FilteredRows.Select(r => r.Name));
        w.Filter = SetupWizardViewModel.FilterConfigured;
        Assert.Equal(["Atlas", "Nova"], w.FilteredRows.Select(r => r.Name));

        w.NextCommand.Execute(null);
        Assert.Equal("Product 1 of 1 · Lab Secret 1.0", w.StepTitle);
        w.NextCommand.Execute(null);
        w.ApplyCommand.Execute(null);

        var saved = m.H.Store.Find("PROD")!;
        Assert.Empty(saved.HiddenProjects);
        Assert.Equal(Fake.ApiKey, m.H.Store.GetApiKey(saved));
        Assert.Equal(("connections", prod.Id), m.Navigations[^1]);
    }

    [Fact]
    public async Task Discover_products_on_connections_opens_the_wizard_for_that_connection()
    {
        await using var m = new ManagerHarness();
        var main = new MainViewModel(m.Ctx);
        var prod = m.H.Store.Find("PROD")!;
        main.Navigate("connections", prod.Id);
        Assert.True(main.Connections.DiscoverCommand.CanExecute(null));

        main.Connections.DiscoverCommand.Execute(null);
        Assert.Same(main.Wizard, main.Page);
        Assert.Equal("connections", main.Current.Key);
        Assert.Equal("Discover products · PROD", main.Wizard.Title);
        for (var i = 0; i < 50 && main.Wizard.IsBusy; i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.True(main.Wizard.IsProductsStep);
        Assert.Equal(3, main.Wizard.Rows.Count);

        main.Wizard.CancelCommand.Execute(null);
        Assert.Same(main.Connections, main.Page);
    }
}

public class ApprovalViewModelTests
{
    private const string ConnectionId = "c0ffee";

    private static readonly ManualTime Clock = new(new DateTimeOffset(2026, 12, 8, 14, 32, 0, TimeSpan.Zero));

    private static ApprovalRequest Read(string tool = "dtrack_get_findings", IReadOnlyList<string>? chain = null) => new()
    {
        Client = "Claude Code",
        Tool = tool,
        Connection = "PROD",
        Projects = ["Atlas / Alpha / Alpha 3.2"],
        Chain = chain ?? [FakeDTrack.Alpha32, FakeDTrack.Alpha, FakeDTrack.Atlas],
        CreatedAt = Clock.Now,
        ExpiresAt = Clock.Now.AddMinutes(2),
    };

    private static string WhyAsked(PermissionSettings s, ApprovalRequest? request = null) =>
        new ApprovalViewModel(request ?? Read(), s, ConnectionId, Clock).Details.Single(d => d.Label == "Why asked").Value;

    [Fact]
    public void Read_approval_headline_details_and_countdown()
    {
        var time = new ManualTime(Clock.Now);
        var settings = new PermissionSettings();
        var alpha = settings.ForProject(ConnectionId, FakeDTrack.Alpha);
        alpha.Groups[ToolGroup.Findings] = PermissionMode.Ask;
        alpha.Label = "Atlas / Alpha";
        var vm = new ApprovalViewModel(Read(), settings, ConnectionId, time);

        Assert.False(vm.IsWrite);
        Assert.Equal("Allow", vm.AllowText);
        Assert.Equal("Ask · Findings", vm.ModeText);
        Assert.Equal("Claude Code wants to read findings in Atlas / Alpha / Alpha 3.2", vm.Headline);
        Assert.Contains(vm.Details, d => d is { Label: "Project", Value: "Atlas / Alpha / Alpha 3.2" });
        Assert.Contains(vm.Details, d => d is { Label: "Data sent", Value: "findings: components, vulnerabilities and analysis states" });
        Assert.Contains(vm.Details, d => d is { Label: "Why asked", Value: "Project set to Ask on Tools & permissions (Atlas / Alpha)" });

        Assert.Equal("Denied in 2:00", vm.Remaining);
        time.Now = time.Now.AddSeconds(36);
        vm.Tick();
        Assert.Equal("Denied in 1:24", vm.Remaining);
        Assert.False(vm.IsExpired);
        time.Now = time.Now.AddMinutes(5);
        vm.Tick();
        Assert.True(vm.IsExpired);
        Assert.Equal("Denied in 0:00", vm.Remaining);
    }

    [Fact]
    public void Why_asked_names_the_level_that_asks()
    {
        var connection = new PermissionSettings();
        connection.ForConnection(ConnectionId).Groups[ToolGroup.Findings] = PermissionMode.Ask;
        Assert.Equal("Connection set to Ask on Tools & permissions", WhyAsked(connection));

        var tool = new PermissionSettings();
        tool.Tools["dtrack_get_findings"] = PermissionMode.Ask;
        Assert.Equal("Tool set to Ask on Tools & permissions", WhyAsked(tool));

        var group = new PermissionSettings();
        group.Groups[ToolGroup.Findings] = PermissionMode.Ask;
        Assert.Equal("Group Findings set to Ask on Tools & permissions", WhyAsked(group));

        // Set on the release itself, without a label: no path in brackets.
        var leaf = new PermissionSettings();
        leaf.ForProject(ConnectionId, FakeDTrack.Alpha32).Groups[ToolGroup.Findings] = PermissionMode.Ask;
        Assert.Equal("Project set to Ask on Tools & permissions", WhyAsked(leaf));

        Assert.Equal("Findings is set to Ask", WhyAsked(new PermissionSettings()));

        var unknown = new ApprovalViewModel(Read("dtrack_unknown"), new PermissionSettings(), ConnectionId, Clock);
        Assert.Equal("Claude Code wants to run dtrack_unknown in Atlas / Alpha / Alpha 3.2", unknown.Headline);
        Assert.Equal("Ask · dtrack_unknown", unknown.ModeText);
        Assert.Contains(unknown.Details, d => d is { Label: "Why asked", Value: "Set to Ask on Tools & permissions" });
    }

    [Fact]
    public void Copy_approval_shows_source_assessment_and_skipped_targets()
    {
        var settings = new PermissionSettings();
        settings.ForConnection(ConnectionId).Groups[ToolGroup.TriageWrite] = PermissionMode.Ask;
        var request = new ApprovalRequest
        {
            Client = "Claude Code",
            Tool = "dtrack_copy_analysis",
            Connection = "PROD",
            Projects = ["Atlas / Alpha / Alpha 3.0", "Atlas / Alpha / Alpha 3.2"],
            FindingCount = 2,
            CreatedAt = Clock.Now,
            ExpiresAt = Clock.Now.AddMinutes(2),
            Write = new WriteApproval
            {
                Action = "copy analysis",
                Phrase = "copy ‹not affected› for CVE-2021-44832 to 2 versions of Alpha",
                ButtonText = "copy 2",
                Count = 2,
                Skipped = 1,
                PreviewId = "p-7f3a91c2",
                PreviewAt = Clock.Now.AddMinutes(-1),
                ChangedSince = 0,
                Comment = "JDBC appender is not configured in any release.",
                Details = "JDBC appender is not configured.",
                Source = "Atlas / Alpha / Alpha 3.1",
                State = "NOT_AFFECTED",
                Justification = "CODE_NOT_REACHABLE",
                First =
                [
                    new ApprovalFinding("Atlas / Alpha / Alpha 3.0", "3.0", "log4j-core 2.14.1", FakeDTrack.Log4j44832, "state, justification, details") { StateBefore = "EXPLOITABLE", StateAfter = "NOT_AFFECTED" },
                    new ApprovalFinding("Atlas / Alpha / Alpha 3.2", "3.2", "log4j-core 2.17.1", FakeDTrack.Log4j44832, "state, justification, details") { StateAfter = "NOT_AFFECTED" },
                    new ApprovalFinding("Lab Secret 1.0", null, "log4j-core 2.14.1", FakeDTrack.Log4j44832, "") { StateBefore = "NOT_SET", SkipReason = "component differs" },
                ],
            },
        };
        var vm = new ApprovalViewModel(request, settings, ConnectionId, Clock);

        Assert.True(vm.IsWrite);
        Assert.Equal("Claude Code wants to copy ‹not affected› for CVE-2021-44832 to 2 versions of Alpha", vm.Headline);
        Assert.Equal("Allow 2 changes", vm.AllowText);
        Assert.Equal("Ask · Triage write", vm.ModeText);
        Assert.Equal("JDBC appender is not configured in any release.", vm.Comment);
        Assert.True(vm.HasSource);
        Assert.Equal("Atlas / Alpha / Alpha 3.1", vm.Source);
        Assert.Equal(
            [new ApprovalDetail("State", "NOT_AFFECTED"), new ApprovalDetail("Justification", "CODE_NOT_REACHABLE"), new ApprovalDetail("Details", "JDBC appender is not configured.")],
            vm.Assessment);

        Assert.Equal("Targets (3)", vm.TargetsTitle);
        Assert.Equal(new ApprovalTargetRow("3.0", "log4j-core 2.14.1", "EXPLOITABLE", "NOT_AFFECTED", null), vm.Targets[0]);
        Assert.Equal(("NOT_SET →", "NOT_AFFECTED"), (vm.Targets[1].StateText, vm.Targets[1].After));
        var skipped = vm.Targets[2];
        Assert.True(skipped.IsSkipped);
        Assert.Equal(("Lab Secret 1.0", null, "skipped · component differs"), (skipped.Version, skipped.After, skipped.StateText));
        Assert.Equal(3, vm.Findings.Count);

        Assert.Contains(vm.Details, d => d is { Label: "Changes", Value: "2 · 1 skipped" });
        Assert.Contains(vm.Details, d => d.Label == "Preview" && d.Value.StartsWith("p-7f3a91c2 · dry run ", StringComparison.Ordinal) && d.Value.EndsWith(" · none changed since", StringComparison.Ordinal));
        Assert.Contains(vm.Details, d => d is { Label: "Why asked", Value: "Connection set to Ask on Tools & permissions" });
        Assert.DoesNotContain(vm.Details, d => d.Value.Contains("JDBC", StringComparison.Ordinal));
        Assert.Equal("Denied in 2:00", vm.Remaining);
    }

    [Fact]
    public void Single_change_and_preview_texts()
    {
        var request = Read("dtrack_set_analysis") with
        {
            Title = "Claude Code wants to set ‹not affected› for CVE-2022-42003 in Alpha 3.2",
            Write = new WriteApproval { Count = 1, State = "NOT_AFFECTED" },
        };
        var vm = new ApprovalViewModel(request, new PermissionSettings(), ConnectionId, Clock);

        Assert.Equal("Claude Code wants to set ‹not affected› for CVE-2022-42003 in Alpha 3.2", vm.Headline);
        Assert.Equal("Allow 1 change", vm.AllowText);
        Assert.False(vm.HasSource);
        Assert.Contains(vm.Details, d => d is { Label: "Preview", Value: "none – written directly" });
        Assert.EndsWith(" · 2 changed since (will be skipped)", ApprovalViewModel.PreviewText(new WriteApproval { PreviewId = "p-1", ChangedSince = 2 }));
        Assert.Equal("p-1", ApprovalViewModel.PreviewText(new WriteApproval { PreviewId = "p-1" }));
    }
}

public class MainViewModelTests
{
    [Fact]
    public async Task Tray_status_navigation_and_autostart()
    {
        await using var m = new ManagerHarness(configure: i => i.KeyExpiresAt = new DateTimeOffset(DateTime.Today.AddDays(5).AddHours(12)));
        var vm = new MainViewModel(m.Ctx);

        Assert.Equal(["Overview", "Connections", "Tools & permissions", "Activity log", "Clients"], vm.NavItems.Select(n => n.Title));
        Assert.Equal(StatusLevel.Warning, vm.OverallLevel);
        Assert.Equal("key in 5 days", Assert.Single(vm.TrayConnections).Status.Text);
        Assert.Equal("no client active", vm.TrayStatus);

        vm.SetAutostart(true);
        Assert.Equal($"\"{m.Env.ManagerExePath}\" --minimized", m.RunKey.Values[AutostartService.ValueName]);
        Assert.True(vm.Autostart);

        await vm.StopAllCommand.ExecuteAsync();
        Assert.Equal("Resume all server instances", vm.StopMenuText);
        Assert.Equal("servers stopped", vm.TrayStatus);

        string? shown = "none";
        vm.ApprovalShowRequested += (_, id) => shown = id;
        vm.Navigate("approval", "r1");
        Assert.Equal("r1", shown);
        vm.Navigate("wizard");
        Assert.Same(vm.Wizard, vm.Page);
        Assert.Equal("connections", vm.Current.Key);
        vm.Navigate("projects");
        Assert.Same(vm.Permissions, vm.Page);
        Assert.Equal("tools", vm.Current.Key);
    }

    [Fact]
    public async Task Show_tree_on_connections_opens_tools_for_that_connection()
    {
        await using var m = new ManagerHarness();
        var other = new Connection { Name = "TEST", Url = "https://dtrack-test.example.local" };
        m.H.Store.Save(other, Fake.ApiKey);
        var vm = new MainViewModel(m.Ctx);
        vm.Navigate("connections", other.Id);
        Assert.Equal("TEST", vm.Connections.Name);

        vm.Connections.ShowTreeCommand.Execute(null);

        Assert.Same(vm.Permissions, vm.Page);
        Assert.Equal("tools", vm.Current.Key);
        Assert.Equal(other.Id, vm.Permissions.SelectedConnection!.Id);
    }
}
