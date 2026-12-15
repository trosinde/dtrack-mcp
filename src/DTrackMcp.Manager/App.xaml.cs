using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using DTrackMcp.Core;
using DTrackMcp.Core.Audit;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.Ipc;
using DTrackMcp.Core.Permissions;
using DTrackMcp.Core.DTrack;
using DTrackMcp.Manager.Core.Clients;
using DTrackMcp.Manager.Core.Ipc;
using DTrackMcp.Manager.Core.Services;
using DTrackMcp.Manager.Core.ViewModels;
using DTrackMcp.Manager.Platform;
using DTrackMcp.Manager.Tray;

namespace DTrackMcp.Manager;

public partial class App : Application
{
    private const string MutexName = @"Local\DTrackMcp-Manager";

    private Mutex? _single;
    private ManagerHost? _host;
    private TrayIcon? _tray;
    private TrayMenuWindow? _menu;
    private MainWindow? _window;
    private MainViewModel? _vm;
    private ManagerContext? _ctx;
    private DispatcherTimer? _timer;
    private DateTime _lastReminderCheck = DateTime.MinValue;
    private DateTime _lastUpdateCheck = DateTime.MinValue;

    public static string Version =>
        typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "1.0.0";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Single connection: a second start asks the running one to show its window.
        // Scoped to the pipe so a test connection with its own DTRACKMCP_PIPE can run beside the real one.
        _single = new Mutex(true, MutexName + "-" + PipeNames.ForCurrentUser(), out var first);
        if (!first)
        {
            SignalRunningInstance();
            Shutdown();
            return;
        }

        var culture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
        DispatcherUnhandledException += OnUnhandled;
        WindowsTheme.Apply(this);

        var paths = AppPaths.Default();
        paths.EnsureCreated();
        var audit = new AuditLog(paths);
        audit.Cleanup();

        ServerSettings settings;
        try
        {
            settings = ServerSettings.Load(paths);
        }
        catch (ConfigurationException)
        {
            settings = new ServerSettings();
        }

        var store = new ConnectionStore(paths, SecretProtectors.CreateDefault());
        var tester = new ConnectionTester(store, settings);
        var env = ManagerEnvironment.FromSystem(Version);
        _host = new ManagerHost(new NamedPipeServerTransport(PipeNames.ForCurrentUser()));
        var host = _host;
        var updates = Updater.Create(paths, async () =>
        {
            // Servers run from the install folder; their files can only be replaced once they have exited.
            var left = await host.RequestServersExitAsync(TimeSpan.FromSeconds(5));
            if (left > 0)
            {
                throw new InvalidOperationException($"{left} MCP servers are still running – close the AI clients and try again.");
            }
        });
        _ctx = new ManagerContext
        {
            Paths = paths,
            Connections = store,
            Permissions = new PermissionStore(paths),
            Audit = audit,
            Host = _host,
            Tester = tester,
            Hierarchy = new HierarchyCatalog(paths, tester),
            Clients = new ClientSetupService(env),
            Autostart = new AutostartService(new WindowsRunKey(), env.ManagerExePath),
            Reminders = new ReminderScheduler(paths),
            Environment = env,
            Dialogs = new WpfDialogs(),
            Dispatcher = new WpfDispatcher(Dispatcher),
            Updates = updates,
            Settings = settings,
        };

        _vm = new MainViewModel(_ctx);
        _vm.ApprovalShowRequested += (_, id) => ShowPendingApproval(id);
        _window = new MainWindow { DataContext = _vm, Icon = TrayIcon.WindowIcon() };
        MainWindow = _window;

        _tray = new TrayIcon();
        _tray.OpenRequested += (_, _) => ShowMain();
        _tray.MenuRequested += (_, _) => ShowMenu();
        _tray.BalloonClicked += (_, _) => ShowMain("connections");
        _menu = new TrayMenuWindow { DataContext = _vm };
        _menu.CommandChosen += (_, c) => OnTrayCommand(c);
        _menu.ConnectionChosen += (_, id) => ShowMain("connections", id);

        _host.ApprovalRequested += (_, r) => Dispatcher.BeginInvoke(() => ShowApproval(r));
        _host.ApprovalClosed += (_, id) => Dispatcher.BeginInvoke(() => ApprovalWindow.CloseFor(id));
        _host.ShowRequested += (_, _) => Dispatcher.BeginInvoke(() => ShowMain());
        _host.Start();

        _vm.PropertyChanged += (_, a) =>
        {
            if (a.PropertyName is nameof(MainViewModel.OverallLevel) or nameof(MainViewModel.TrayStatus)
                or nameof(MainViewModel.PendingCount) or nameof(MainViewModel.IsStopped))
            {
                UpdateTrayIcon();
            }
        };
        UpdateTrayIcon();

        // Silent check at start and every six hours while running (family update standard).
        var checkUpdates = UpdateSettings.Load(paths).CheckOnStart;
        if (checkUpdates)
        {
            _lastUpdateCheck = DateTime.Now;
            _ = updates.CheckAsync();
        }

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) =>
        {
            _vm.RefreshLive();
            UpdateTrayIcon();
            if (checkUpdates && DateTime.Now - _lastUpdateCheck > UpdateSettings.CheckInterval)
            {
                _lastUpdateCheck = DateTime.Now;
                _ = updates.CheckAsync();
            }

            if (DateTime.Now - _lastReminderCheck > TimeSpan.FromHours(1))
            {
                CheckReminders();
            }
        };
        _timer.Start();

        if (!e.Args.Contains("--minimized"))
        {
            ShowMain(_ctx.SafeConnections().Count == 0 ? "wizard" : null);
        }
    }

    private void ShowMain(string? page = null, string? argument = null)
    {
        if (_window is null || _vm is null)
        {
            return;
        }

        if (page is not null)
        {
            _vm.Navigate(page, argument);
        }

        _window.ShowAndActivate();
    }

    private void ShowMenu()
    {
        _vm?.RefreshTray();
        _menu?.ShowAtCursor();
    }

    private void OnTrayCommand(TrayCommand command)
    {
        switch (command)
        {
            case TrayCommand.Open:
                ShowMain();
                break;
            case TrayCommand.Approvals:
                ShowPendingApproval(null);
                break;
            case TrayCommand.StopResume:
                _vm?.StopAllCommand.Execute(null);
                break;
            case TrayCommand.ToggleAutostart:
                _vm?.SetAutostart(!_vm.Autostart);
                break;
            case TrayCommand.Exit:
                ExitApp();
                break;
        }
    }

    /// <summary>Brings an open approval window to the front, or opens it again from the host's pending list.</summary>
    private void ShowPendingApproval(string? requestId)
    {
        if (ApprovalWindow.Activate(requestId) || _host is null)
        {
            return;
        }

        var pending = _host.PendingApprovals;
        var request = pending.FirstOrDefault(r => r.RequestId == requestId) ?? pending.FirstOrDefault();
        if (request is not null)
        {
            ShowApproval(request);
        }
    }

    private void ShowApproval(ApprovalRequest request)
    {
        if (_ctx is null || ApprovalWindow.IsOpenFor(request.RequestId))
        {
            return;
        }

        _vm?.RefreshTray();
        var connectionId = _ctx.SafeConnections().FirstOrDefault(i => string.Equals(i.Name, request.Connection, StringComparison.OrdinalIgnoreCase))?.Id;
        var w = new ApprovalWindow(new ApprovalViewModel(request, _ctx.SafePermissions(), connectionId));
        w.Answered += async (_, approved) =>
        {
            if (_host is not null)
            {
                await _host.RespondAsync(request.RequestId, approved);
            }

            _vm?.RefreshLive();
        };
        w.ShowStacked();
    }

    private void UpdateTrayIcon()
    {
        if (_vm is null || _tray is null)
        {
            return;
        }

        var state = _vm.IsStopped ? TrayState.Stopped
            : _vm.OverallLevel == StatusLevel.Error ? TrayState.Error
            : _vm.OverallLevel == StatusLevel.Warning || _vm.HasPending ? TrayState.Attention
            : TrayState.Running;
        var tip = _vm.HasPending ? $"{TrayIcon.AppName} – {_vm.PendingMenuText}" : $"{TrayIcon.AppName} – {_vm.TrayStatus}";
        _tray.SetStatus(state, tip);
    }

    private void CheckReminders()
    {
        _lastReminderCheck = DateTime.Now;
        if (_ctx is null || _tray is null)
        {
            return;
        }

        var due = _ctx.Reminders.Due(_ctx.SafeConnections());
        if (due.Count == 0)
        {
            return;
        }

        _tray.ShowBalloon("Renew API key", string.Join("\n", due.Select(d => d.Text)), warning: true);
        _ctx.Reminders.MarkShown(due.Select(d => d.Connection));
    }

    private void ExitApp()
    {
        _timer?.Stop();
        ApprovalWindow.CloseAll();
        _menu?.Close();
        if (_window is not null)
        {
            _window.AllowClose = true;
            _window.Close();
        }

        _tray?.Dispose();
        _tray = null;
        if (_host is not null)
        {
            // Pending approvals end with "Manager exited" on the server side.
            _host.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
        }

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _single?.Dispose();
        base.OnExit(e);
    }

    private static void SignalRunningInstance()
    {
        try
        {
            var stream = new NamedPipeClientTransport(PipeNames.ForCurrentUser()).ConnectAsync(TimeSpan.FromSeconds(2), CancellationToken.None).GetAwaiter().GetResult();
            if (stream is not null)
            {
                using (stream)
                {
                    new IpcWriter(stream).SendAsync(new IpcMessage { Type = MessageTypes.Show }).GetAwaiter().GetResult();
                }
            }
        }
        catch (System.IO.IOException)
        {
        }
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        _ctx?.Dialogs.Error("Unexpected error", e.Exception.Message);
    }
}
