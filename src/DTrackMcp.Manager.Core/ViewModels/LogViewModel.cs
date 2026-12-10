using System.Collections.ObjectModel;
using System.Globalization;
using DTrackMcp.Core.Audit;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Writes;
using DTrackMcp.Manager.Core.Mvvm;
using DTrackMcp.Manager.Core.Services;

namespace DTrackMcp.Manager.Core.ViewModels;

public sealed record LogRow(AuditRecord Record, string Time, string Client, string Tool, string Scope, string Findings, string Duration, Pill Result)
{
    public string? RequestId => Record.RequestId;

    public bool IsPending => Record.Outcome == AuditOutcome.Pending;

    public string? JobId => Record.JobId;
}

/// <summary>One finding of a job in the details: project, vulnerability, component, change, result and reason.</summary>
public sealed record JobFindingRow(string Project, string Vulnerability, string Component, string Change, Pill Result, string Reason);

/// <summary>Details of a selected write job: preview, approval and result per finding.</summary>
public sealed record JobDetails(WriteJob Job, string Title, IReadOnlyList<ApprovalDetail> Details, IReadOnlyList<JobFindingRow> Findings);

/// <summary>Page "Log": every tool call of the last 30 days, metadata only.</summary>
public sealed class LogViewModel : ObservableObject
{
    public const string AllClients = "All clients";
    public const string AllConnections = "All connections";
    public const string AllResults = "All results";
    public const string WriteJobs = "Write jobs and previews";
    public const string PrivacyNote = "Every tool call, kept 30 days. No API keys, no comment or details texts.";

    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");

    private readonly ManagerContext _ctx;
    private IReadOnlyList<AuditRecord> _all = [];
    private string _period = "Today";
    private string _clientFilter = AllClients;
    private string _connectionFilter = AllConnections;
    private string _resultFilter = AllResults;
    private string _summary = "";
    private LogRow? _selectedRow;
    private JobDetails? _selectedJob;
    private Dictionary<string, WriteJob> _jobs = [];
    private readonly JobStore _jobStore;

    public LogViewModel(ManagerContext ctx)
    {
        _ctx = ctx;
        _jobStore = new JobStore(ctx.Paths, ctx.Time);
        ExportCommand = new RelayCommand(Export);
        OpenFolderCommand = new RelayCommand(() => _ctx.Dialogs.OpenFolder(_ctx.Paths.LogsDirectory));
        Refresh();
    }

    public static IReadOnlyList<string> Periods { get; } = ["Today", "7 days", "30 days"];

    public static IReadOnlyList<string> ResultFilters { get; } = [AllResults, "Errors", "Denied / blocked", "Waiting", WriteJobs];

    public ObservableCollection<string> ClientFilters { get; } = [AllClients];

    public ObservableCollection<string> ConnectionFilters { get; } = [AllConnections];

    public ObservableCollection<LogRow> Rows { get; } = [];

    public RelayCommand ExportCommand { get; }

    public RelayCommand OpenFolderCommand { get; }

    /// <summary>Details of the selected write job; null for other rows.</summary>
    public JobDetails? SelectedJob { get => _selectedJob; private set { if (Set(ref _selectedJob, value)) { OnPropertyChanged(nameof(HasSelectedJob)); } } }

    public bool HasSelectedJob => SelectedJob is not null;

    public string PrivacyText => PrivacyNote;

    public string Period { get => _period; set { if (Set(ref _period, value ?? "Today")) { Apply(); } } }

    public string ClientFilter { get => _clientFilter; set { if (Set(ref _clientFilter, value ?? AllClients)) { Apply(); } } }

    public string ConnectionFilter { get => _connectionFilter; set { if (Set(ref _connectionFilter, value ?? AllConnections)) { Apply(); } } }

    public string ResultFilter { get => _resultFilter; set { if (Set(ref _resultFilter, value ?? AllResults)) { Apply(); } } }

    /// <summary>"37 calls · avg. 0.6 s".</summary>
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    /// <summary>Selecting a waiting row opens its approval window.</summary>
    public LogRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (!Set(ref _selectedRow, value))
            {
                return;
            }

            SelectedJob = value?.JobId is { } jobId && _jobs.TryGetValue(jobId, out var job) ? Details(job, _all) : null;
            if (value is { IsPending: true, RequestId: { } id } && _ctx.Host.PendingApprovals.Any(p => p.RequestId == id))
            {
                _ctx.Navigate("approval", id);
            }
        }
    }

    /// <summary>Most recent first; the pending and the final record of one approval shown as one row.</summary>
    public static IReadOnlyList<AuditRecord> Collapse(IEnumerable<AuditRecord> records)
    {
        var result = new List<AuditRecord>();
        var seen = new HashSet<string>();
        foreach (var r in records.OrderByDescending(r => r.Time))
        {
            if (r.RequestId is { } id && !seen.Add(id))
            {
                continue;
            }

            result.Add(r);
        }

        return result;
    }

    public void Refresh()
    {
        var now = _ctx.Time.GetUtcNow();
        _all = Collapse(_ctx.Audit.Read(now.AddDays(-30), now.AddMinutes(1)));
        _jobs = _jobStore.List().ToDictionary(j => j.JobId, StringComparer.Ordinal);
        AddMissing(ClientFilters, _all.Select(r => r.Client));
        AddMissing(ConnectionFilters, _ctx.SafeConnections().Select(i => i.Name).Concat(_all.Select(r => r.Connection).OfType<string>()));
        Apply();
    }

    private static void AddMissing(ObservableCollection<string> target, IEnumerable<string> values)
    {
        foreach (var v in values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (!target.Contains(v, StringComparer.OrdinalIgnoreCase))
            {
                target.Add(v);
            }
        }
    }

    public IEnumerable<AuditRecord> Filtered()
    {
        var today = _ctx.Today;
        var from = Period switch
        {
            "7 days" => today.AddDays(-6),
            "30 days" => today.AddDays(-29),
            _ => today,
        };
        return _all.Where(r => DateOnly.FromDateTime(r.Time.ToLocalTime().DateTime) >= from && Matches(r));
    }

    private bool Matches(AuditRecord r)
    {
        if (ClientFilter != AllClients && !string.Equals(r.Client, ClientFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (ConnectionFilter != AllConnections && !string.Equals(r.Connection, ConnectionFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return ResultFilter switch
        {
            "Errors" => r.Outcome == AuditOutcome.Error,
            "Denied / blocked" => r.Outcome is AuditOutcome.Denied or AuditOutcome.Blocked,
            "Waiting" => r.Outcome == AuditOutcome.Pending,
            WriteJobs => r.Step is not null,
            _ => true,
        };
    }

    private void Apply()
    {
        var rows = Filtered().ToList();
        Rows.Clear();
        foreach (var r in rows)
        {
            Rows.Add(ToRow(r, _ctx.Today));
        }

        if (SelectedJob is { } selected)
        {
            SelectedJob = _jobs.TryGetValue(selected.Job.JobId, out var fresh) ? Details(fresh, _all) : null;
        }

        var done = rows.Where(r => r.Outcome is AuditOutcome.Ok or AuditOutcome.Error).ToList();
        Summary = rows.Count == 0
            ? "no calls"
            : (rows.Count == 1 ? "1 call" : $"{rows.Count} calls")
              + (done.Count == 0 ? "" : $" · avg. {(done.Average(r => r.DurationMs) / 1000.0).ToString("0.0", Culture)} s");
    }

    public static LogRow ToRow(AuditRecord r, DateOnly today)
    {
        var local = r.Time.ToLocalTime();
        var time = DateOnly.FromDateTime(local.DateTime) == today ? local.ToString("HH:mm:ss", Culture) : local.ToString("dd.MM. HH:mm", Culture);
        var level = r.Outcome switch
        {
            AuditOutcome.Ok => StatusLevel.Ok,
            AuditOutcome.Pending => StatusLevel.Warning,
            AuditOutcome.Error => StatusLevel.Error,
            _ => (StatusLevel?)null,
        };
        var result = r.Result;
        var duration = r.Outcome is AuditOutcome.Pending or AuditOutcome.Denied or AuditOutcome.Blocked
            ? "–"
            : (r.DurationMs / 1000.0).ToString("0.0", Culture) + " s";
        var scope = string.Join(" · ", new[] { r.Connection, r.Project }.Where(s => !string.IsNullOrEmpty(s)));
        var findings = r.Findings is { } f ? f.ToString("#,0", Culture).Replace(",", " ", StringComparison.Ordinal) : "–";
        return new LogRow(r, time, r.Client, r.Tool, scope.Length == 0 ? "–" : scope, findings, duration, new Pill(result, level));
    }

    /// <summary>Job details: title, preview, approval and result per finding (with reasons).</summary>
    public static JobDetails Details(WriteJob job, IEnumerable<AuditRecord> records)
    {
        var title = (job.Summary.Length == 0 ? job.Tool : job.Summary) + " · job " + job.JobId;
        var dryRun = job.PreviewId is null ? null : records.FirstOrDefault(r => r.PreviewId == job.PreviewId && r.Step == WriteStep.DryRun);
        var execute = records.FirstOrDefault(r => r.JobId == job.JobId);
        var time = job.Time.ToLocalTime().ToString("dd.MM. HH:mm:ss", Culture);
        var details = new List<ApprovalDetail>
        {
            new("Job", $"{job.JobId} · {job.Tool} · {time}"),
            new("By", $"{(job.User.Length == 0 ? "?" : job.User)} via {job.Client}"),
            new("Connection", job.Connection),
            new("Preview", job.PreviewId is null ? "none (single finding)"
                : job.PreviewId + (dryRun is null ? "" : " · dry run " + dryRun.Time.ToLocalTime().ToString("HH:mm:ss", Culture))),
        };
        if (job.Step == WriteStep.Execute)
        {
            details.Add(new ApprovalDetail("Approval", execute?.RequestId is null ? "not asked (Allowed)" : "asked · allowed"));
        }

        details.Add(new ApprovalDetail("Result", $"{job.Done} done, {job.Skipped} skipped, {job.Failed} failed"));
        var findings = job.Findings
            .OrderBy(f => f.Result == WriteResult.Done ? 1 : 0)
            .ThenBy(f => f.Project, StringComparer.OrdinalIgnoreCase)
            .Select(f => new JobFindingRow(f.Project, f.VulnId, f.Component,
                f.Result == WriteResult.Skipped ? f.StateBefore ?? "" : f.StateBefore is null && f.StateAfter is null ? "" : $"{f.StateBefore ?? "NOT_SET"} → {f.StateAfter ?? f.StateBefore ?? "NOT_SET"}",
                new Pill(f.Result, f.Result switch
                {
                    WriteResult.Done => StatusLevel.Ok,
                    WriteResult.Skipped => StatusLevel.Warning,
                    _ => StatusLevel.Error,
                }), f.Reason ?? ""))
            .ToList();
        return new JobDetails(job, title, details, findings);
    }

    private void Export()
    {
        var path = _ctx.Dialogs.SaveFile("Export log", $"dtrack-mcp-log-{_ctx.Today:yyyyMMdd}.csv", "CSV file (*.csv)|*.csv");
        if (path is null)
        {
            return;
        }

        AuditLog.ExportCsv(Filtered().OrderBy(r => r.Time), path);
        _ctx.Dialogs.Info("Export", $"{Rows.Count} entries exported:\n{path}");
    }
}
