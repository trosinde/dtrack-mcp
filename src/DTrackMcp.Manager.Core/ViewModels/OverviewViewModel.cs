using System.Collections.ObjectModel;
using DTrackMcp.Core.Audit;
using DTrackMcp.Core.Connections;
using DTrackMcp.Manager.Core.Clients;
using DTrackMcp.Manager.Core.Mvvm;

namespace DTrackMcp.Manager.Core.ViewModels;

/// <summary>One line of the "Connections" table.</summary>
public sealed record OverviewConnectionRow(
    string Id,
    string Name,
    string Host,
    string Version,
    Pill Expiry,
    string Releases,
    Pill Rights,
    Pill Status);

public sealed record ClientRow(ClientKind Kind, string Name, string Detail, Pill Status);

/// <summary>An active AI session (one dtrack-mcp.exe).</summary>
public sealed record SessionRow(string Client, string ProcessId, string Since, string LastCall);

/// <summary>Page "Overview".</summary>
public sealed class OverviewViewModel : ObservableObject
{
    public const string RightsNote = "¹ Permissions of the API key at the last connection test: read = VIEW_VULNERABILITY, write = VULNERABILITY_ANALYSIS_UPDATE, policy = VIEW_POLICY_VIOLATION.";

    private readonly ManagerContext _ctx;
    private string _serverStatus = "";
    private Pill _serverPill = new("", null);
    private string _pauseButtonText = "Stop";
    private string _connectionsText = "";
    private string _connectionsHint = "";
    private StatusLevel? _connectionsHintLevel;
    private int _callsToday;
    private string _writesText = "";
    private int _errors24h;
    private string _errorsHint = "";
    private int _pendingCount;
    private string _pendingHint = "";

    public OverviewViewModel(ManagerContext ctx)
    {
        _ctx = ctx;
        RestartCommand = new AsyncCommand(RestartAsync);
        PauseCommand = new AsyncCommand(TogglePauseAsync);
        AddConnectionCommand = new RelayCommand(() => _ctx.Navigate("wizard", null));
        ManageCommand = new RelayCommand(p => _ctx.Navigate("connections", (p as OverviewConnectionRow)?.Id));
        ConnectCommand = new RelayCommand(() => _ctx.Navigate("clients", null));
        Refresh();
    }

    public ObservableCollection<OverviewConnectionRow> Connections { get; } = [];

    public ObservableCollection<ClientRow> Clients { get; } = [];

    public ObservableCollection<SessionRow> Sessions { get; } = [];

    public AsyncCommand RestartCommand { get; }

    public AsyncCommand PauseCommand { get; }

    public RelayCommand AddConnectionCommand { get; }

    public RelayCommand ManageCommand { get; }

    public RelayCommand ConnectCommand { get; }

    public string RightsNoteText => RightsNote;

    public string ServerStatus { get => _serverStatus; private set => Set(ref _serverStatus, value); }

    public Pill ServerPill { get => _serverPill; private set => Set(ref _serverPill, value); }

    public string ServerDetail => "stdio · approvals via named pipe (this user only) · writes only assessments";

    public string PauseButtonText { get => _pauseButtonText; private set => Set(ref _pauseButtonText, value); }

    public bool HasSessions => Sessions.Count > 0;

    /// <summary>"2 · 48 releases".</summary>
    public string ConnectionsText { get => _connectionsText; private set => Set(ref _connectionsText, value); }

    public string ConnectionsHint { get => _connectionsHint; private set => Set(ref _connectionsHint, value); }

    public StatusLevel? ConnectionsHintLevel { get => _connectionsHintLevel; private set => Set(ref _connectionsHintLevel, value); }

    public int CallsToday { get => _callsToday; private set => Set(ref _callsToday, value); }

    /// <summary>"3 assessments changed" today.</summary>
    public string WritesText { get => _writesText; private set => Set(ref _writesText, value); }

    public int Errors24h { get => _errors24h; private set => Set(ref _errors24h, value); }

    public string ErrorsHint { get => _errorsHint; private set => Set(ref _errorsHint, value); }

    public int PendingCount { get => _pendingCount; private set => Set(ref _pendingCount, value); }

    public string PendingHint { get => _pendingHint; private set => Set(ref _pendingHint, value); }

    public void Refresh()
    {
        var now = _ctx.Time.GetUtcNow();
        var servers = _ctx.Host.Servers;

        ServerStatus = _ctx.Host.IsPaused ? "MCP server stopped" : "MCP server running";
        ServerPill = new Pill(_ctx.Host.IsPaused ? "stopped" : "running", _ctx.Host.IsPaused ? StatusLevel.Warning : StatusLevel.Ok);
        PauseButtonText = _ctx.Host.IsPaused ? "Resume" : "Stop";

        var connections = _ctx.SafeConnections();
        Connections.Clear();
        var projectTotal = 0;
        foreach (var i in connections)
        {
            var s = _ctx.StatusOf(i);
            var tree = _ctx.Hierarchy.TreeOf(i.Id);
            var releases = tree.Leaves().Count(l => !i.IsHidden(tree.Chain(l.Uuid).Select(n => n.Uuid)));
            projectTotal += releases;
            Connections.Add(new OverviewConnectionRow(
                i.Id,
                i.Name,
                HostOf(i.Url),
                VersionText(i),
                ExpiryPill(i, s),
                tree.Count == 0 ? "–" : releases.ToString(System.Globalization.CultureInfo.InvariantCulture),
                RightsPill(i.Rights),
                StatusPill(s)));
        }

        ConnectionsText = connections.Count == 0 ? "0" : projectTotal == 0 ? $"{connections.Count}" : $"{connections.Count} · {projectTotal} releases";
        var broken = connections.Count(i => _ctx.StatusOf(i).Level == StatusLevel.Error);
        var soon = connections.Count(i => _ctx.StatusOf(i).Level == StatusLevel.Warning);
        (ConnectionsHint, ConnectionsHintLevel) = (broken, soon) switch
        {
            ( > 0, _) => (broken == 1 ? "1 connection not usable" : $"{broken} connections not usable", StatusLevel.Error),
            (_, > 0) => (soon == 1 ? "1 API key expires soon" : $"{soon} API keys expire soon", StatusLevel.Warning),
            _ when connections.Count == 0 => ("no connection yet", (StatusLevel?)null),
            _ => ("all API keys valid", StatusLevel.Ok),
        };

        var records = LogViewModel.Collapse(_ctx.Audit.Read(now.AddHours(-24), now.AddMinutes(1)));
        var todays = records.Where(r => DateOnly.FromDateTime(r.Time.ToLocalTime().DateTime) == _ctx.Today && r.Outcome != AuditOutcome.Pending).ToList();
        CallsToday = todays.Count;
        var written = todays.Where(r => r.IsWrite).Sum(r => r.Done ?? 0);
        WritesText = written == 0 ? "no assessment changed" : written == 1 ? "1 assessment changed" : $"{written} assessments changed";
        var errors = records.Where(r => r.Outcome == AuditOutcome.Error).ToList();
        Errors24h = errors.Count;
        ErrorsHint = errors.Count == 0 ? "none" : errors[0].Result;

        var pending = _ctx.Host.PendingApprovals;
        PendingCount = pending.Count;
        PendingHint = pending.Count == 0 ? "none" : $"check {pending[0].Tool}";

        Sessions.Clear();
        foreach (var s in servers)
        {
            Sessions.Add(new SessionRow(s.ClientName, s.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                RelativeTime.Since(s.ConnectedAt, now).Replace(" ago", ""), RelativeTime.Since(s.LastCall, now)));
        }

        OnPropertyChanged(nameof(HasSessions));

        Clients.Clear();
        foreach (var state in _ctx.Clients.DetectAll())
        {
            Clients.Add(ClientRowFor(state, servers, records, now));
        }
    }

    internal static ClientRow ClientRowFor(ClientState state, IReadOnlyList<Ipc.ServerProcess> servers, IReadOnlyList<AuditRecord> recent, DateTimeOffset now)
    {
        var active = servers.Where(s => ClientSetupService.Matches(state.Kind, s.ClientName)).ToList();
        if (active.Count > 0)
        {
            var last = active.Max(s => s.LastCall ?? s.ConnectedAt);
            var sessions = active.Count == 1 ? "1 session" : $"{active.Count} sessions";
            return new ClientRow(state.Kind, state.Name, $"{sessions} · {RelativeTime.Since(last, now)}", new Pill("active", StatusLevel.Ok));
        }

        if (state.Problem is not null)
        {
            return new ClientRow(state.Kind, state.Name, "config file faulty", new Pill("check", StatusLevel.Error, state.Problem));
        }

        var seen = recent.Any(r => ClientSetupService.Matches(state.Kind, r.Client));
        return state.IsConfigured || seen
            ? new ClientRow(state.Kind, state.Name, "set up · not connected", new Pill("set up", StatusLevel.Ok))
            : new ClientRow(state.Kind, state.Name, "not set up", new Pill("not set up", null));
    }

    public static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Authority : url;

    public static string VersionText(Connection i) => i.Detected is { } d ? $"Dependency-Track {d.Version}" : "not tested yet";

    /// <summary>"read · write · policy" from the key's permissions; "?" when not tested.</summary>
    public static Pill RightsPill(KeyRights? rights)
    {
        if (rights is null)
        {
            return new Pill("?", null, "Not tested yet");
        }

        if (rights.Value(DtPermissions.ViewPortfolio) != RightValue.Yes)
        {
            return new Pill("no access", StatusLevel.Error, "The key lacks VIEW_PORTFOLIO");
        }

        var parts = new List<string>();
        if (rights.Value(DtPermissions.ViewVulnerability) == RightValue.Yes)
        {
            parts.Add("read");
        }

        if (rights.Value(DtPermissions.VulnerabilityAnalysisUpdate) == RightValue.Yes)
        {
            parts.Add("write");
        }

        if (rights.Value(DtPermissions.ViewPolicyViolation) == RightValue.Yes)
        {
            parts.Add("policy");
        }

        return new Pill(parts.Count == 0 ? "portfolio only" : string.Join(" · ", parts), parts.Count == 3 ? StatusLevel.Ok : StatusLevel.Warning);
    }

    public static Pill ExpiryPill(Connection i, ConnectionStatus s) =>
        i.KeyExpiresAt is null ? new Pill("no expiry", null) : new Pill(s.ExpiryText, s.ExpiryText == "expired" ? StatusLevel.Error : s.Level == StatusLevel.Warning ? StatusLevel.Warning : StatusLevel.Ok);

    public static Pill StatusPill(ConnectionStatus s) => s.Level switch
    {
        StatusLevel.Ok => new Pill("OK", StatusLevel.Ok),
        StatusLevel.Warning => new Pill("renew API key", StatusLevel.Warning),
        _ => new Pill(s.StatusText == "401" ? "401 API key rejected" : s.StatusText, StatusLevel.Error),
    };

    private async Task RestartAsync()
    {
        await _ctx.Host.ReloadAsync();
        Refresh();
    }

    private async Task TogglePauseAsync()
    {
        if (_ctx.Host.IsPaused)
        {
            await _ctx.Host.ResumeAsync();
        }
        else
        {
            await _ctx.Host.PauseAsync();
        }

        Refresh();
    }
}
