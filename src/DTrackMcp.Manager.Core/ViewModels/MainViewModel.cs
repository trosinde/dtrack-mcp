using System.Collections.ObjectModel;
using DTrackMcp.Core;
using DTrackMcp.Core.Connections;
using DTrackMcp.Manager.Core.Mvvm;
using DTrackMcp.Manager.Core.Services;

namespace DTrackMcp.Manager.Core.ViewModels;

public sealed record NavItem(string Key, string Title, string Icon);

public sealed record TrayConnectionItem(string Id, string Name, Pill Status);

/// <summary>Main window: navigation, footer and the pages; also feeds the tray menu.</summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly ManagerContext _ctx;
    private NavItem _current;
    private object _page;
    private StatusLevel _overallLevel = StatusLevel.Ok;
    private string _trayStatus = "";
    private bool _autostart;

    public MainViewModel(ManagerContext ctx)
    {
        _ctx = ctx;
        ctx.Navigate = (key, arg) => ctx.Dispatcher.Post(() => Navigate(key, arg));
        Overview = new OverviewViewModel(ctx);
        Connections = new ConnectionsViewModel(ctx);
        Permissions = new PermissionsViewModel(ctx);
        Clients = new ClientsViewModel(ctx);
        Log = new LogViewModel(ctx);
        Wizard = new SetupWizardViewModel(ctx);

        NavItems =
        [
            new("overview", "Overview", "home"),
            new("connections", "Connections", "key"),
            new("tools", "Tools & permissions", "shield"),
            new("log", "Activity log", "list"),
            new("clients", "Clients", "monitor"),
        ];
        _current = NavItems[0];
        _page = Overview;
        NavigateCommand = new RelayCommand(p => Navigate(p as string ?? (p as NavItem)?.Key ?? "overview"));
        ToggleAutostartCommand = new RelayCommand(() => SetAutostart(!Autostart));
        StopAllCommand = new AsyncCommand(ToggleStopAsync);
        UpdateCommand = new AsyncCommand(ApplyUpdateAsync, () => ctx.Updates?.CanApply == true,
            ex => ctx.Dialogs.Error("Update", ex.Message));
        if (ctx.Updates is { } updates)
        {
            updates.PropertyChanged += (_, _) => ctx.Dispatcher.Post(() =>
            {
                OnPropertyChanged(nameof(FooterVersion));
                OnPropertyChanged(nameof(CanUpdate));
                UpdateCommand.RaiseCanExecuteChanged();
            });
        }

        ctx.ConfigurationChanged += (_, _) => ctx.Dispatcher.Post(RefreshAll);
        ctx.Host.Changed += (_, _) => ctx.Dispatcher.Post(RefreshLive);
        _autostart = ctx.Autostart.IsEnabled;
        RefreshTray();
    }

    public OverviewViewModel Overview { get; }

    public ConnectionsViewModel Connections { get; }

    public PermissionsViewModel Permissions { get; }

    public ClientsViewModel Clients { get; }

    public LogViewModel Log { get; }

    public SetupWizardViewModel Wizard { get; }

    public IReadOnlyList<NavItem> NavItems { get; }

    public RelayCommand NavigateCommand { get; }

    public RelayCommand ToggleAutostartCommand { get; }

    /// <summary>Tray "Stop all server instances" / "Resume all server instances".</summary>
    public AsyncCommand StopAllCommand { get; }

    /// <summary>The app opens the approval window for this request id (Log row, tray, notification).</summary>
    public event EventHandler<string?>? ApprovalShowRequested;

    public NavItem Current
    {
        get => _current;
        set
        {
            if (value is not null && value != _current)
            {
                Navigate(value.Key);
            }
        }
    }

    public object Page { get => _page; private set => Set(ref _page, value); }

    public string FooterInstall => _ctx.Environment.IsInstalled ? "User installation · no admin" : "Portable · no admin";

    public string FooterVersion => $"v{_ctx.Environment.Version} · {_ctx.Updates?.StatusText ?? _ctx.UpdateStatus}";

    public AsyncCommand UpdateCommand { get; }

    public bool CanUpdate => _ctx.Updates?.CanApply == true;

    public ObservableCollection<TrayConnectionItem> TrayConnections { get; } = [];

    /// <summary>Tray icon: Ok = running, Warning = approval waiting or key expires soon, Error = a connection not usable.</summary>
    public StatusLevel OverallLevel { get => _overallLevel; private set => Set(ref _overallLevel, value); }

    public bool IsStopped => _ctx.Host.IsPaused;

    /// <summary>"2 clients active · 1 approval open".</summary>
    public string TrayStatus { get => _trayStatus; private set => Set(ref _trayStatus, value); }

    public int PendingCount => _ctx.Host.PendingApprovals.Count;

    public bool HasPending => PendingCount > 0;

    public string PendingMenuText => $"Show open approval ({PendingCount})";

    public string StopMenuText => _ctx.Host.IsPaused ? "Resume all server instances" : "Stop all server instances";

    public bool Autostart { get => _autostart; private set => Set(ref _autostart, value); }

    public void SetAutostart(bool enabled)
    {
        _ctx.Autostart.Set(enabled);
        Autostart = _ctx.Autostart.IsEnabled;
    }

    /// <summary>Switches pages; asks about unsaved changes on the page being left.</summary>
    public bool Navigate(string key, string? argument = null)
    {
        if (key == "approval")
        {
            ApprovalShowRequested?.Invoke(this, argument);
            return true;
        }

        if (Page == Connections && key != "connections" && !Connections.ConfirmLeave())
        {
            return false;
        }

        if (Page == Permissions && key != "tools" && !Permissions.ConfirmLeave())
        {
            return false;
        }

        // The wizard belongs to "Connections" in the navigation.
        var navKey = key == "wizard" ? "connections" : key == "projects" ? "tools" : key;
        _current = NavItems.FirstOrDefault(n => n.Key == navKey) ?? NavItems[0];
        OnPropertyChanged(nameof(Current));
        Page = key switch
        {
            "connections" => Connections,
            "projects" => Permissions,
            "tools" => Permissions,
            "clients" => Clients,
            "log" => Log,
            "wizard" => Wizard,
            _ => Overview,
        };

        switch (Page)
        {
            case SetupWizardViewModel w when argument is null:
                w.StartNew();
                break;
            case SetupWizardViewModel w:
                _ = DiscoverAsync(w, argument);
                break;
            case OverviewViewModel o:
                o.Refresh();
                break;
            case ConnectionsViewModel i when argument is not null || !i.IsDirty:
                i.Reload(argument);
                break;
            case PermissionsViewModel t:
                _ = t.ShowAsync(argument);
                break;
            case ClientsViewModel c:
                c.Refresh();
                break;
            case LogViewModel l:
                l.Refresh();
                break;
        }

        return true;
    }

    /// <summary>"Discover products" for an existing connection; a failure ends up as a dialog, not an unobserved task.</summary>
    private async Task DiscoverAsync(SetupWizardViewModel wizard, string connectionId)
    {
        try
        {
            await wizard.StartForConnectionAsync(connectionId);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ConfigurationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            _ctx.Dialogs.Error("Discover products", ex.Message);
        }
    }

    /// <summary>Asks first: running servers are stopped for the update and the Manager restarts.</summary>
    private async Task ApplyUpdateAsync()
    {
        var updates = _ctx.Updates;
        if (updates is null || !updates.CanApply)
        {
            return;
        }

        if (!_ctx.Dialogs.Confirm("Update available",
                $"Install version {updates.AvailableVersion}?\n\nRunning MCP servers are stopped; AI clients lose the Dependency-Track tools briefly and start them again on the next call. The Manager restarts afterwards."))
        {
            return;
        }

        await updates.ApplyAsync();
        if (updates.State == UpdateState.Failed)
        {
            _ctx.Dialogs.Error("Update failed", updates.Error ?? "unknown error");
        }
    }

    /// <summary>Called periodically (every 2 s) and on host events.</summary>
    public void RefreshLive()
    {
        if (Page == Overview)
        {
            Overview.Refresh();
        }
        else if (Page == Log)
        {
            Log.Refresh();
        }

        RefreshTray();
    }

    public void RefreshAll()
    {
        Overview.Refresh();
        if (!Permissions.IsDirty)
        {
            Permissions.Reload();
        }

        RefreshTray();
    }

    public void RefreshTray()
    {
        var clients = _ctx.Host.Servers.Count;
        var pending = PendingCount;
        var parts = new List<string>
        {
            _ctx.Host.IsPaused ? "servers stopped" : clients switch { 0 => "no client active", 1 => "1 client active", _ => $"{clients} clients active" },
        };
        if (pending > 0)
        {
            parts.Add(pending == 1 ? "1 approval open" : $"{pending} approvals open");
        }

        TrayStatus = string.Join(" · ", parts);

        TrayConnections.Clear();
        var worst = StatusLevel.Ok;
        foreach (var i in _ctx.SafeConnections())
        {
            var s = _ctx.StatusOf(i);
            var pill = s.Level switch
            {
                StatusLevel.Ok => new Pill("OK", StatusLevel.Ok),
                StatusLevel.Warning => new Pill("key " + s.ExpiryText, StatusLevel.Warning),
                _ => OverviewViewModel.StatusPill(s),
            };
            TrayConnections.Add(new TrayConnectionItem(i.Id, i.Name, pill));
            worst = (StatusLevel)Math.Max((int)worst, (int)s.Level);
        }

        if ((pending > 0 || _ctx.Host.IsPaused) && worst == StatusLevel.Ok)
        {
            worst = StatusLevel.Warning;
        }

        OverallLevel = worst;
        foreach (var n in new[] { nameof(PendingCount), nameof(HasPending), nameof(PendingMenuText), nameof(StopMenuText), nameof(IsStopped), nameof(FooterVersion) })
        {
            OnPropertyChanged(n);
        }
    }

    private async Task ToggleStopAsync()
    {
        if (_ctx.Host.IsPaused)
        {
            await _ctx.Host.ResumeAsync();
        }
        else
        {
            await _ctx.Host.PauseAsync();
        }

        RefreshTray();
        Overview.Refresh();
    }
}
