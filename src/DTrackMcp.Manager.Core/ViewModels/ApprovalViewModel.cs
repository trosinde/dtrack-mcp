using DTrackMcp.Core;
using DTrackMcp.Core.Ipc;
using DTrackMcp.Core.Permissions;
using DTrackMcp.Core.Tools;
using DTrackMcp.Manager.Core.Mvvm;

namespace DTrackMcp.Manager.Core.ViewModels;

public sealed record ApprovalDetail(string Label, string Value);

/// <summary>A target row of a write approval: version, component, state before → after, or skipped with reason.</summary>
public sealed record ApprovalTargetRow(string Version, string Component, string Before, string? After, string? SkipReason)
{
    public bool IsSkipped => SkipReason is not null;

    /// <summary>"IN_TRIAGE →" for changes, "skipped · component differs" for skipped targets.</summary>
    public string StateText => IsSkipped ? "skipped · " + SkipReason : Before + " →";
}

/// <summary>The approval window: "&lt;Client&gt; wants to … in &lt;project&gt;", details, countdown, Deny / Allow.</summary>
public sealed class ApprovalViewModel : ObservableObject
{
    private readonly TimeProvider _time;
    private string _remaining = "";

    public ApprovalViewModel(ApprovalRequest request, PermissionSettings settings, string? connectionId, TimeProvider? time = null)
    {
        Request = request;
        _time = time ?? TimeProvider.System;
        Write = request.Write;
        var group = ToolCatalog.Find(request.Tool)?.Group;
        ModeText = "Ask · " + (group?.Display() ?? request.Tool);
        if (Write is { } w)
        {
            Headline = string.IsNullOrWhiteSpace(request.Title) ? $"{Client(request)} wants to {w.Phrase}" : request.Title;
            AllowText = w.Count == 1 ? "Allow 1 change" : $"Allow {w.Count} changes";
            Comment = w.Comment;
            Source = w.Source;
            Findings = w.First;
            Assessment =
            [
                .. w.State is { } st ? [new ApprovalDetail("State", st)] : Array.Empty<ApprovalDetail>(),
                .. w.Justification is { } j ? [new ApprovalDetail("Justification", j)] : Array.Empty<ApprovalDetail>(),
                .. w.Response is { } r ? [new ApprovalDetail("Response", r)] : Array.Empty<ApprovalDetail>(),
                .. w.Suppressed is { } sup ? [new ApprovalDetail("Suppressed", sup ? "yes" : "no")] : Array.Empty<ApprovalDetail>(),
                .. w.Details is { } d ? [new ApprovalDetail("Details", d)] : Array.Empty<ApprovalDetail>(),
            ];
            Targets = w.First.Select(f => new ApprovalTargetRow(
                f.Version ?? f.Path, f.Component, f.StateBefore ?? "NOT_SET", f.SkipReason is null ? f.StateAfter : null, f.SkipReason)).ToList();
            TargetsTitle = $"Targets ({w.Count + w.Skipped})";
            Details =
            [
                new("Tool", request.Tool),
                new("Connection", request.Connection ?? "–"),
                new("Changes", w.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + (w.Skipped > 0 ? $" · {w.Skipped} skipped" : "")),
                new("Preview", PreviewText(w)),
                new("Writes", "the analysis of these findings in Dependency-Track (PUT /api/v1/analysis)"),
                new("Why asked", WhyAsked(request, settings, connectionId)),
            ];
            Tick();
            return;
        }

        Headline = $"{Client(request)} wants to {Action(request.Tool)} in {ProjectText(request.Projects)}";
        Details =
        [
            new("Tool", request.Tool),
            new("Connection", request.Connection ?? "–"),
            new(request.Projects.Count == 1 ? "Project" : "Projects", ProjectList(request.Projects)),
            .. request.FindingCount is { } n ? [new ApprovalDetail("Findings", n.ToString(System.Globalization.CultureInfo.InvariantCulture))] : Array.Empty<ApprovalDetail>(),
            new("Data sent", DataSent(request.Tool)),
            new("Why asked", WhyAsked(request, settings, connectionId)),
        ];
        Tick();
    }

    public ApprovalRequest Request { get; }

    /// <summary>"Ask · Triage write".</summary>
    public string ModeText { get; }

    public string Headline { get; }

    public IReadOnlyList<ApprovalDetail> Details { get; }

    /// <summary>Set for dtrack_set_analysis and dtrack_copy_analysis.</summary>
    public WriteApproval? Write { get; }

    public bool IsWrite => Write is not null;

    /// <summary>"Allow" for reads, "Allow 3 changes" for writes.</summary>
    public string AllowText { get; } = "Allow";

    /// <summary>The comment that will be added. Shown only here, never stored.</summary>
    public string? Comment { get; }

    /// <summary>Copy: the source release.</summary>
    public string? Source { get; }

    public bool HasSource => Source is not null;

    /// <summary>The new assessment: state, justification, response, details.</summary>
    public IReadOnlyList<ApprovalDetail> Assessment { get; } = [];

    public IReadOnlyList<ApprovalTargetRow> Targets { get; } = [];

    public string TargetsTitle { get; } = "";

    /// <summary>The findings of a write as sent by the server.</summary>
    public IReadOnlyList<ApprovalFinding> Findings { get; } = [];

    /// <summary>"Denied in 1:24".</summary>
    public string Remaining { get => _remaining; private set => Set(ref _remaining, value); }

    public bool IsExpired => _time.GetUtcNow() >= Request.ExpiresAt;

    /// <summary>Updates the countdown; call once per second.</summary>
    public void Tick()
    {
        var left = Request.ExpiresAt - _time.GetUtcNow();
        if (left < TimeSpan.Zero)
        {
            left = TimeSpan.Zero;
        }

        Remaining = $"Denied in {(int)left.TotalMinutes}:{left.Seconds:00}";
        OnPropertyChanged(nameof(IsExpired));
    }

    /// <summary>"p-7f3a91c2 · dry run 10:12 · 1 changed since (skipped)" or "none – written directly".</summary>
    public static string PreviewText(WriteApproval w)
    {
        if (w.PreviewId is null)
        {
            return "none – written directly";
        }

        var text = w.PreviewId + (w.PreviewAt is { } at ? $" · dry run {at.ToLocalTime():HH:mm}" : "");
        return w.ChangedSince switch
        {
            null => text,
            0 => text + " · none changed since",
            var n => text + $" · {n} changed since (will be skipped)",
        };
    }

    private static string Client(ApprovalRequest r) => string.IsNullOrWhiteSpace(r.Client) ? "An AI client" : r.Client;

    public static string Action(string tool) => tool switch
    {
        "dtrack_get_vulnerability" => "read a vulnerability",
        "dtrack_find_affected" => "find affected releases",
        "dtrack_find_component" => "search components",
        "dtrack_get_hierarchy" => "read the product tree",
        "dtrack_get_project_versions" => "list releases",
        "dtrack_get_findings" => "read findings",
        "dtrack_diff_findings" => "compare findings of two releases",
        "dtrack_get_policy_violations" => "read policy violations",
        "dtrack_get_analysis" => "read an assessment",
        "dtrack_find_related_analyses" => "read assessments in other releases",
        _ => "run " + tool,
    };

    public static string DataSent(string tool) => tool switch
    {
        "dtrack_get_analysis" or "dtrack_find_related_analyses" => "assessments with details and comments",
        "dtrack_get_findings" or "dtrack_diff_findings" or "dtrack_find_affected" => "findings: components, vulnerabilities and analysis states",
        "dtrack_get_policy_violations" => "policy names, conditions and components",
        "dtrack_find_component" => "component names, versions and projects",
        "dtrack_get_hierarchy" or "dtrack_get_project_versions" => "project names, versions and counts",
        _ => "vulnerability data",
    };

    private static string ProjectText(IReadOnlyList<string> projects) => projects.Count switch
    {
        0 => "all projects",
        1 => projects[0],
        _ => $"{projects.Count} projects",
    };

    private static string ProjectList(IReadOnlyList<string> projects) =>
        projects.Count == 0 ? "–" : string.Join(", ", projects.Take(10)) + (projects.Count > 10 ? $" and {projects.Count - 10} more" : "");

    private static string WhyAsked(ApprovalRequest r, PermissionSettings settings, string? connectionId)
    {
        if (ToolCatalog.Find(r.Tool) is not { } tool)
        {
            return "Set to Ask on Tools & permissions";
        }

        var (_, source, setOn) = PermissionEvaluator.Resolve(settings, tool, connectionId, r.Chain);
        var label = setOn is not null && connectionId is not null && settings.Projects.TryGetValue(PermissionSettings.ProjectKey(connectionId, setOn), out var m) ? m.Label : null;
        var where = label is null ? "" : $" ({label})";
        return source switch
        {
            ModeSource.ProjectTool or ModeSource.ProjectGroup or ModeSource.NodeTool or ModeSource.NodeGroup => $"Project set to Ask on Tools & permissions{where}",
            ModeSource.ConnectionTool or ModeSource.ConnectionGroup => "Connection set to Ask on Tools & permissions",
            ModeSource.Tool => "Tool set to Ask on Tools & permissions",
            ModeSource.Group => $"Group {tool.Group.Display()} set to Ask on Tools & permissions",
            _ => $"{tool.Group.Display()} is set to Ask",
        };
    }
}
