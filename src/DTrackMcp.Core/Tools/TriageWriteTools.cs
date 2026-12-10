using System.Text.Json;
using System.Text.Json.Nodes;
using DTrackMcp.Core.Audit;
using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Hierarchy;
using DTrackMcp.Core.Ipc;
using DTrackMcp.Core.Permissions;
using DTrackMcp.Core.Writes;

namespace DTrackMcp.Core.Tools;

/// <summary>
/// Use case 3, writing: set or copy the analysis of findings. The only tools that write; an analysis is
/// never overwritten silently – more than one finding needs a dry run first, and a finding whose analysis
/// changed since it was read is skipped and reported.
/// </summary>
internal static class TriageWriteTools
{
    private const int Listed = 50;

    public static readonly ToolDefinition SetAnalysis = new(
        "dtrack_set_analysis",
        ToolGroup.TriageWrite,
        "Sets the analysis of one or more findings (same new values for all): state, justification (only with NOT_AFFECTED), response, details (required for NOT_AFFECTED and FALSE_POSITIVE), comment, suppressed. More than one finding: run with dryRun=true (default then), show the preview to the user, then call again with previewId only. Pass the “stamp” from dtrack_get_analysis per finding: a finding changed since then is skipped. Only when the user asks for it.",
        Schema.Create()
            .Add("findings", new JsonObject
            {
                ["type"] = "array",
                ["description"] = "Findings to change: project (leaf path, “name version” or UUID), vulnerability (ID or finding key), optional component (when several are affected) and stamp (from dtrack_get_analysis).",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["project"] = new JsonObject { ["type"] = "string" },
                        ["vulnerability"] = new JsonObject { ["type"] = "string" },
                        ["component"] = new JsonObject { ["type"] = "string" },
                        ["stamp"] = new JsonObject { ["type"] = "string" },
                    },
                    ["required"] = new JsonArray("project", "vulnerability"),
                },
            })
            .Str("state", "New analysis state.", false, [.. AnalysisValues.States])
            .Str("justification", "Why not affected (only with state NOT_AFFECTED).", false, [.. AnalysisValues.Justifications])
            .Str("response", "Vendor response.", false, [.. AnalysisValues.Responses])
            .Str("details", "Analysis details – why the decision was made. Required for NOT_AFFECTED and FALSE_POSITIVE.")
            .Str("comment", "Comment added to the finding's history (an attribution line is added automatically).")
            .Bool("suppressed", "Suppress the finding (true) or unsuppress it (false).")
            .Bool("dryRun", "Only preview (default: true for more than one finding).")
            .Str("previewId", "Execute this preview (from a dry run); give nothing else.")
            .Connection()
            .Build(),
        SetAnalysisAsync);

    public static readonly ToolDefinition CopyAnalysis = new(
        "dtrack_copy_analysis",
        ToolGroup.TriageWrite,
        "Copies the analysis of a vulnerability from one release to other releases: named leaves or all leaves under a node, aliases included. Targets that are already assessed (other than NOT_SET/IN_TRIAGE) are skipped unless overwrite=true; a target whose affected component has another version is skipped unless allowComponentChange=true. Always run the dry run first (default), show it to the user, then call again with previewId only. Only when the user asks for it.",
        Schema.Create()
            .Str("vulnerability", "Vulnerability ID (CVE, GHSA …).", required: true)
            .Project("source", "The release whose analysis is copied (leaf path, “name version” or UUID).", required: true)
            .Str("component", "Component in the source when the vulnerability affects several.")
            .StrArray("targets", "Target leaves (paths, “name version” or UUIDs).")
            .Project("node", "Instead of targets: all leaves under this node (the source is left out).")
            .Bool("overwrite", "Also overwrite targets that are already assessed (default false).")
            .Bool("allowComponentChange", "Also copy where the affected component has another version than in the source (default false).")
            .Bool("dryRun", "Only preview (default true).")
            .Str("previewId", "Execute this preview (from a dry run); give nothing else.")
            .Connection()
            .Build(),
        CopyAnalysisAsync);

    private static readonly string[] SetArgs = ["findings", "state", "justification", "response", "details", "comment", "suppressed", "dryRun"];
    private static readonly string[] CopyArgs = ["vulnerability", "source", "component", "targets", "node", "overwrite", "allowComponentChange", "dryRun"];

    // ---- dtrack_set_analysis ---------------------------------------------------------------------

    private static async Task<string> SetAnalysisAsync(ToolInvocation inv)
    {
        if (inv.Args.String("previewId") is { } previewId)
        {
            return await ExecutePreviewAsync(inv, SetAnalysis.Name, previewId, SetArgs).ConfigureAwait(false);
        }

        var ct = inv.CancellationToken;
        var requests = FindingRequests(inv.Args.Raw("findings"));
        var state = Enum(inv.Args.String("state"), AnalysisValues.States, "state");
        var justification = Enum(inv.Args.String("justification"), AnalysisValues.Justifications, "justification");
        var response = Enum(inv.Args.String("response"), AnalysisValues.Responses, "response");
        var details = inv.Args.String("details");
        var comment = inv.Args.String("comment");
        bool? suppressed = inv.Args.Has("suppressed") ? inv.Args.Bool("suppressed") : null;
        if (state is null && justification is null && response is null && details is null && comment is null && suppressed is null)
        {
            throw new ToolArgumentException("Nothing to change – give state, justification, response, details, comment or suppressed.");
        }

        var tree = await inv.DT.TreeAsync(ct).ConfigureAwait(false);
        var targets = new List<PreviewTarget>();
        var notes = new List<string>();
        foreach (var r in requests)
        {
            var leaf = FindingTools.Leaf(inv, tree, r.Project);
            var findings = await TriageReadTools.ResolveFindingsAsync(inv, leaf.Uuid, r.Vulnerability, r.Component).ConfigureAwait(false);
            if (findings.Count > 1 && r.Component is null)
            {
                notes.Add($"{tree.PathOf(leaf.Uuid)}: {r.Vulnerability} affects {findings.Count} components – all are changed.");
            }

            foreach (var f in findings)
            {
                var current = await inv.DT.Client.GetAnalysisAsync(leaf.Uuid, f.Component.Uuid, f.Vulnerability.Uuid, ct).ConfigureAwait(false);
                var before = Values(current);
                var newState = state ?? before.State;
                var after = new AnalysisValuesSet(
                    newState,
                    newState == AnalysisValues.NotAffected ? justification ?? before.Justification : null,
                    response ?? before.Response,
                    suppressed ?? before.Suppressed,
                    details ?? before.Details);
                CheckRules(after, justification, details, state);
                targets.Add(new PreviewTarget
                {
                    ProjectUuid = leaf.Uuid,
                    Path = tree.PathOf(leaf.Uuid),
                    Version = leaf.Version,
                    ComponentUuid = f.Component.Uuid,
                    Component = f.Component.Display,
                    VulnerabilityUuid = f.Vulnerability.Uuid,
                    VulnId = f.Vulnerability.VulnId,
                    Stamp = r.Stamp ?? current.Stamp,
                    Before = before,
                    After = after,
                    SkipReason = r.Stamp is not null && r.Stamp != current.Stamp ? WriteReasons.ChangedSinceRead
                        : SameValues(before, after) && comment is null ? WriteReasons.NoChange : null,
                });
            }
        }

        targets = targets.DistinctBy(t => t.ProjectUuid + t.Key).ToList();
        var preview = await BuildPreviewAsync(inv, SetAnalysis.Name, tree, targets, comment, PhraseForSet(state, targets)).ConfigureAwait(false);
        var dryRun = inv.Args.Has("dryRun") ? inv.Args.Bool("dryRun") : preview.ToWrite.Count > 1;
        if (!dryRun && preview.ToWrite.Count > 1)
        {
            throw new ToolArgumentException($"{preview.ToWrite.Count} findings would change – run with dryRun=true first, show the preview to the user, then execute it with previewId.");
        }

        return dryRun
            ? DryRunAnswer(inv, SetAnalysis.Name, tree, preview, notes)
            : await ExecuteAsync(inv, SetAnalysis.Name, preview, fromPreview: false, notes).ConfigureAwait(false);
    }

    private static void CheckRules(AnalysisValuesSet after, string? justificationGiven, string? detailsGiven, string? stateGiven)
    {
        if (justificationGiven is not null && after.State != AnalysisValues.NotAffected)
        {
            throw new ToolArgumentException($"A justification is only allowed with state {AnalysisValues.NotAffected} (state would be {after.State}).");
        }

        if (stateGiven is AnalysisValues.NotAffected or AnalysisValues.FalsePositive && string.IsNullOrWhiteSpace(detailsGiven))
        {
            throw new ToolArgumentException($"State {stateGiven} needs “details” – say why, so the decision can be followed later.");
        }
    }

    private static string PhraseForSet(string? state, IReadOnlyList<PreviewTarget> targets)
    {
        var vulns = targets.Select(t => t.VulnId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var what = state is null ? "change the analysis" : $"set {WriteText.StateName(state)}";
        var vuln = vulns.Count == 1 ? vulns[0] : $"{vulns.Count} vulnerabilities";
        return $"{what} for {vuln} in {Where(targets)}";
    }

    // ---- dtrack_copy_analysis --------------------------------------------------------------------

    private static async Task<string> CopyAnalysisAsync(ToolInvocation inv)
    {
        if (inv.Args.String("previewId") is { } previewId)
        {
            return await ExecutePreviewAsync(inv, CopyAnalysis.Name, previewId, CopyArgs).ConfigureAwait(false);
        }

        var ct = inv.CancellationToken;
        var id = inv.Args.RequiredString("vulnerability");
        var overwrite = inv.Args.Bool("overwrite");
        var allowComponentChange = inv.Args.Bool("allowComponentChange");
        var tree = await inv.DT.TreeAsync(ct).ConfigureAwait(false);
        var source = FindingTools.Leaf(inv, tree, inv.Args.RequiredString("source"));

        // The source is only read: Triage read decides whether that is allowed.
        await Targets.AuthorizeAsync(inv, tree, [source], scopes => inv.AuthorizeRead(TriageReadTools.GetAnalysis, scopes)).ConfigureAwait(false);
        var sourceFindings = await TriageReadTools.ResolveFindingsAsync(inv, source.Uuid, id, inv.Args.String("component")).ConfigureAwait(false);
        if (sourceFindings.Count > 1)
        {
            throw new ToolArgumentException($"{id} affects {sourceFindings.Count} components in {tree.PathOf(source.Uuid)}: {string.Join(", ", sourceFindings.Select(f => f.Component.Display))}. Name one with “component”.");
        }

        var sf = sourceFindings[0];
        var sa = await inv.DT.Client.GetAnalysisAsync(source.Uuid, sf.Component.Uuid, sf.Vulnerability.Uuid, ct).ConfigureAwait(false);
        if (!AnalysisValues.IsAssessed(sa.State) && sa.State != AnalysisValues.InTriage)
        {
            throw new ToolArgumentException($"{tree.PathOf(source.Uuid)} has no analysis for {sf.Vulnerability.VulnId} in {sf.Component.Display} (state {sa.State}) – nothing to copy.");
        }

        var targetLeaves = TargetLeaves(inv, tree, source);
        var vuln = await VulnLookup.ResolveAsync(inv.DT.Client, id, withAliases: true, ct).ConfigureAwait(false);
        var after = Values(sa);
        var sourceLabel = tree.Live.Find(source.Uuid)?.Label ?? source.Name;

        // Which targets Triage write would refuse (dry run: Ask passes, Blocked drops out).
        var auth = await inv.AuthorizeWrite(targetLeaves.Select(l => tree.Scope(l.Uuid)).ToList(), null).ConfigureAwait(false);
        var blocked = auth.Refused.Select(r => r.Project.Uuid).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var targets = new List<PreviewTarget>();
        foreach (var leaf in targetLeaves)
        {
            var path = tree.PathOf(leaf.Uuid);
            if (blocked.Contains(leaf.Uuid))
            {
                targets.Add(Placeholder(leaf, path, sf, WriteReasons.Blocked, after));
                continue;
            }

            var found = await VulnLookup.FindingsAsync(inv.DT.Client, leaf.Uuid, vuln, ct).ConfigureAwait(false);
            if (found.Count == 0)
            {
                targets.Add(Placeholder(leaf, path, sf, WriteReasons.NotPresent, after));
                continue;
            }

            foreach (var f in found)
            {
                var current = await inv.DT.Client.GetAnalysisAsync(leaf.Uuid, f.Component.Uuid, f.Vulnerability.Uuid, ct).ConfigureAwait(false);
                var before = Values(current);
                var sameComponent = string.Equals(f.Component.Name, sf.Component.Name, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(f.Component.Group, sf.Component.Group, StringComparison.OrdinalIgnoreCase);
                var sameVersion = sameComponent && string.Equals(f.Component.Version, sf.Component.Version, StringComparison.OrdinalIgnoreCase);
                string? skip = !sameVersion && !allowComponentChange ? WriteReasons.ComponentDiffers
                    : AnalysisValues.IsAssessed(before.State) && !overwrite ? WriteReasons.AlreadyAssessed
                    : SameValues(before, after) ? WriteReasons.NoChange
                    : null;
                targets.Add(new PreviewTarget
                {
                    ProjectUuid = leaf.Uuid,
                    Path = path,
                    Version = leaf.Version,
                    ComponentUuid = f.Component.Uuid,
                    Component = f.Component.Display,
                    VulnerabilityUuid = f.Vulnerability.Uuid,
                    VulnId = f.Vulnerability.VulnId,
                    Stamp = current.Stamp,
                    Before = before,
                    After = after,
                    SkipReason = skip,
                });
            }
        }

        var comment = $"Copied from {sourceLabel} via MCP";
        var phrase = $"copy {WriteText.StateName(after.State)} for {sf.Vulnerability.VulnId} from {sourceLabel} to {Where(targets.Where(t => t.SkipReason is null).ToList())}";
        var preview = (await BuildPreviewAsync(inv, CopyAnalysis.Name, tree, targets, comment, phrase).ConfigureAwait(false)) with { Source = tree.PathOf(source.Uuid) };
        var notes = new List<string> { $"Source: {tree.PathOf(source.Uuid)}, {sf.Component.Display}, {WriteText.Changes(AnalysisValues2.Empty, after)}." };
        notes.AddRange(auth.Refused.Select(r => $"{r.Project.Path}: {r.Reason}").Take(5));
        var dryRun = !inv.Args.Has("dryRun") || inv.Args.Bool("dryRun");
        if (!dryRun && preview.ToWrite.Count > 1)
        {
            throw new ToolArgumentException($"{preview.ToWrite.Count} findings would change – run with dryRun=true first, show the preview to the user, then execute it with previewId.");
        }

        return dryRun
            ? DryRunAnswer(inv, CopyAnalysis.Name, tree, preview, notes)
            : await ExecuteAsync(inv, CopyAnalysis.Name, preview, fromPreview: false, notes).ConfigureAwait(false);
    }

    private static IReadOnlyList<ProjectNode> TargetLeaves(ToolInvocation inv, TreeView tree, ProjectNode source)
    {
        var list = inv.Args.StringList("targets");
        var node = inv.Args.String("node");
        if (list.Count == 0 && node is null)
        {
            throw new ToolArgumentException("Give “targets” (leaves) or “node” (all leaves under it).");
        }

        if (list.Count > 0 && node is not null)
        {
            throw new ToolArgumentException("Give either “targets” or “node”, not both.");
        }

        var leaves = node is not null
            ? tree.Live.LeavesUnder(Targets.Single(inv, tree, node).Uuid).ToList()
            : list.Select(t => FindingTools.Leaf(inv, tree, t)).ToList();
        leaves = leaves.Where(l => !l.Uuid.Equals(source.Uuid, StringComparison.OrdinalIgnoreCase)).DistinctBy(l => l.Uuid).ToList();
        if (leaves.Count == 0)
        {
            throw new ToolArgumentException("No target left besides the source.");
        }

        var max = Math.Max(1, inv.DT.Settings.MaxLeavesPerCall);
        if (leaves.Count > max)
        {
            throw new ToolArgumentException($"{leaves.Count} target projects – more than {max} per call. Narrow the node.");
        }

        return leaves;
    }

    private static PreviewTarget Placeholder(ProjectNode leaf, string path, DtFinding source, string reason, AnalysisValuesSet after) => new()
    {
        ProjectUuid = leaf.Uuid,
        Path = path,
        Version = leaf.Version,
        ComponentUuid = "",
        Component = source.Component.Name,
        VulnerabilityUuid = "",
        VulnId = source.Vulnerability.VulnId,
        Before = AnalysisValues2.Empty,
        After = after,
        SkipReason = reason,
    };

    // ---- shared ----------------------------------------------------------------------------------

    private static Task<WritePreview> BuildPreviewAsync(ToolInvocation inv, string tool, TreeView tree, List<PreviewTarget> targets, string? comment, string phrase)
    {
        var limit = Math.Max(1, inv.DT.Settings.MaxWriteFindings);
        var toWrite = targets.Count(t => t.SkipReason is null);
        if (toWrite > limit)
        {
            throw new ToolArgumentException($"{toWrite} findings would change – more than the limit of {limit} per job (set in DTrack MCP Manager). Narrow the request.");
        }

        inv.WriteStep = WriteStep.DryRun;
        inv.Projects = targets.Select(t => t.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var now = inv.Time.GetUtcNow();
        return Task.FromResult(new WritePreview
        {
            Id = PreviewStore.NewId(),
            Tool = tool,
            Phrase = phrase,
            Comment = inv.DT.Connection.AuditComment ? WithAttribution(comment, inv.Client, inv.Time.GetLocalNow()) : comment,
            ConnectionId = inv.DT.Connection.Id,
            ConnectionName = inv.DT.Connection.Name,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(Math.Max(1, inv.DT.Settings.PreviewMinutes)),
            Targets = targets,
        });
    }

    /// <summary>The key is shared, so Dependency-Track cannot tell who decided: every change carries the Windows user and the client.</summary>
    internal static string WithAttribution(string? comment, string client, DateTimeOffset time)
    {
        var line = Writes.Attribution.Line(Environment.UserName, client, time);
        return string.IsNullOrWhiteSpace(comment) ? line : comment.Trim() + "\n\n" + line;
    }


    private static string DryRunAnswer(ToolInvocation inv, string tool, TreeView tree, WritePreview p, List<string> notes)
    {
        inv.FindingCount = p.ToWrite.Count;
        var skipped = p.Targets.Where(t => t.SkipReason is not null).ToList();
        var body = new JsonObject
        {
            ["dryRun"] = true,
            ["connection"] = p.ConnectionName,
            ["count"] = p.ToWrite.Count,
            ["changes"] = Output.Array(p.ToWrite.Take(Listed).Select(t => (JsonNode)new JsonObject
            {
                ["path"] = t.Path,
                ["component"] = t.Component,
                ["vulnerability"] = t.VulnId,
                ["change"] = t.Changes,
            })),
            ["skipped"] = Output.Array(skipped.Take(Listed).Select(t => (JsonNode)new JsonObject
            {
                ["path"] = t.Path,
                ["component"] = t.ComponentUuid.Length == 0 ? null : t.Component,
                ["reason"] = t.SkipReason,
                ["state"] = t.ComponentUuid.Length == 0 ? null : t.Before.State,
            })),
            ["notes"] = Output.Strings(notes),
        };
        if (p.ToWrite.Count == 0)
        {
            return Output.Format($"Nothing to change: {Output.Count(skipped.Count, "target")} skipped.", body);
        }

        inv.Previews.Add(p);
        inv.PreviewId = p.Id;
        var definition = ToolCatalog.Find(tool)!;
        var mode = p.ToWrite.Select(t => PermissionEvaluator.Evaluate(definition, inv.DT.Connection, tree.Scope(t.ProjectUuid), inv.Permissions).Mode).Max();
        body.Insert(1, "previewId", p.Id);
        body.Insert(2, "validUntil", Output.Date(p.ExpiresAt));
        body["mode"] = mode.ToString();
        body["next"] = $"To write, call {tool} with previewId=\"{p.Id}\" and nothing else" + (mode == PermissionMode.Ask ? " – the user is asked to approve." : ".");
        return Output.Format($"Preview {p.Id} · nothing changed. Would {p.Phrase} ({Output.Count(p.ToWrite.Count, "finding")}, {skipped.Count} skipped).", body);
    }

    private static async Task<string> ExecutePreviewAsync(ToolInvocation inv, string tool, string previewId, string[] notWithPreview)
    {
        if (notWithPreview.FirstOrDefault(inv.Args.Has) is { } extra)
        {
            throw new ToolArgumentException($"With “previewId” give nothing else (got “{extra}”) – the preview fixes findings and values. For a different selection make a new dry run.");
        }

        inv.WriteStep = WriteStep.Execute;
        inv.PreviewId = previewId;
        var peek = inv.Previews.Peek(previewId);
        if (peek is not null && peek.Tool != tool)
        {
            throw new ToolArgumentException($"Preview {previewId} was made by {peek.Tool} – execute it with {peek.Tool}.");
        }

        if (peek is not null && peek.ConnectionId != inv.DT.Connection.Id)
        {
            throw new ToolArgumentException($"Preview {previewId} belongs to connection {peek.ConnectionName}.");
        }

        var preview = inv.Previews.Take(previewId)
            ?? throw new ToolArgumentException($"Preview {previewId} unknown or expired – make a new dry run.");
        return await ExecuteAsync(inv, tool, preview, fromPreview: true, []).ConfigureAwait(false);
    }

    private static async Task<string> ExecuteAsync(ToolInvocation inv, string tool, WritePreview p, bool fromPreview, List<string> notes)
    {
        var session = inv.DT;
        var ct = inv.CancellationToken;
        var writer = session.Writer ?? throw new InvalidOperationException("This session cannot write.");
        var engine = new WriteEngine(session.Client, writer);
        var toWrite = p.ToWrite;
        inv.WriteStep = WriteStep.Execute;
        inv.Projects = p.Projects;
        inv.FindingCount = toWrite.Count;

        var tree = await session.TreeAsync(ct).ConfigureAwait(false);
        if (toWrite.Count == 0)
        {
            // Everything skipped (e.g. changed since read): nothing to approve, nothing to write.
            return DryRunAnswer(inv, tool, tree, p, notes);
        }

        var scopes = toWrite.Select(t => t.ProjectUuid).Distinct(StringComparer.OrdinalIgnoreCase).Select(tree.Scope).ToList();

        int? changedSince = null;
        var definition = ToolCatalog.Find(tool)!;
        if (fromPreview && scopes.Any(s => PermissionEvaluator.Evaluate(definition, session.Connection, s, inv.Permissions).Mode == PermissionMode.Ask))
        {
            var stamps = await Task.WhenAll(toWrite.Select(t => session.Client.GetAnalysisAsync(t.ProjectUuid, t.ComponentUuid, t.VulnerabilityUuid, ct))).ConfigureAwait(false);
            changedSince = toWrite.Where((t, i) => t.Stamp is not null && stamps[i].Stamp != t.Stamp).Count();
        }

        var approval = new WriteApproval
        {
            Action = tool == CopyAnalysis.Name ? "copy analysis" : "set analysis",
            Phrase = p.Phrase,
            ButtonText = $"{(tool == CopyAnalysis.Name ? "copy" : "set")} {toWrite.Count}",
            Count = toWrite.Count,
            Skipped = p.Targets.Count - toWrite.Count,
            PreviewId = fromPreview ? p.Id : null,
            PreviewAt = fromPreview ? p.CreatedAt : null,
            ChangedSince = changedSince,
            Comment = p.Comment,
            Details = toWrite.Select(t => t.After.Details).FirstOrDefault(d => d is not null),
            Source = p.Source,
            State = Common(toWrite, t => t.After.State),
            Justification = Common(toWrite, t => t.After.Justification),
            Response = Common(toWrite, t => t.After.Response),
            Suppressed = toWrite.Select(t => t.After.Suppressed).Distinct().Count() == 1 ? toWrite[0].After.Suppressed : null,
            First = toWrite.Take(Listed)
                .Select(t => new ApprovalFinding(t.Path, t.Version, t.Component, t.VulnId, t.Changes) { StateBefore = t.Before.State, StateAfter = t.After.State })
                .Concat(p.Targets.Where(t => t.SkipReason is not null).Take(Math.Max(0, Listed - toWrite.Count))
                    .Select(t => new ApprovalFinding(t.Path, t.Version, t.Component, t.VulnId, "") { StateBefore = t.Before.State, SkipReason = t.SkipReason }))
                .ToList(),
        };
        var auth = await inv.AuthorizeWrite(scopes, approval).ConfigureAwait(false);
        if (auth.Allowed.Count == 0)
        {
            throw new ToolRefusedException(string.Join("; ", auth.Refused.Select(r => r.Reason).Distinct()) + ".", "blocked", AuditOutcome.Blocked);
        }

        var refused = auth.Refused.ToDictionary(r => r.Project.Uuid, r => r.Reason, StringComparer.OrdinalIgnoreCase);
        var targets = p.Targets.Select(t => t.SkipReason is null && refused.ContainsKey(t.ProjectUuid) ? t with { SkipReason = WriteReasons.Blocked } : t).ToList();
        var results = await engine.ExecuteAsync(targets, p.Comment, ct).ConfigureAwait(false);

        var job = new WriteJob
        {
            JobId = JobStore.NewId(),
            Time = inv.Time.GetUtcNow(),
            Client = inv.Client,
            User = Environment.UserName,
            Tool = tool,
            Step = WriteStep.Execute,
            ConnectionId = session.Connection.Id,
            Connection = session.Connection.Name,
            Summary = p.Phrase,
            PreviewId = fromPreview ? p.Id : null,
            Findings = results,
        };
        inv.Jobs?.Save(job);
        inv.JobId = job.JobId;
        inv.WriteCounts = (job.Done, job.Skipped, job.Failed);

        JsonNode Item(JobFinding r) => new JsonObject { ["path"] = r.Project, ["component"] = r.Component, ["vulnerability"] = r.VulnId, ["reason"] = r.Reason };
        return Output.Format($"{p.Phrase}: {job.Done} done, {job.Skipped} skipped, {job.Failed} failed (job {job.JobId}).", new JsonObject
        {
            ["jobId"] = job.JobId,
            ["previewId"] = job.PreviewId,
            ["connection"] = job.Connection,
            ["done"] = Output.Array(results.Where(r => r.Result == WriteResult.Done).Select(Item)),
            ["skipped"] = Output.Array(results.Where(r => r.Result == WriteResult.Skipped).Select(Item)),
            ["failed"] = Output.Array(results.Where(r => r.Result == WriteResult.Failed).Select(Item)),
            ["notes"] = Output.Strings(notes),
        });
    }

    private static string? Common(IReadOnlyList<PreviewTarget> targets, Func<PreviewTarget, string?> value)
    {
        var values = targets.Select(value).Distinct().ToList();
        return values.Count == 1 ? values[0] : null;
    }

    private static AnalysisValuesSet Values(DtAnalysis a) => new(a.State, a.Justification, a.Response, a.Suppressed, a.Details);

    private static bool SameValues(AnalysisValuesSet a, AnalysisValuesSet b) =>
        a.State == b.State && a.Justification == b.Justification && a.Response == b.Response && a.Suppressed == b.Suppressed && a.Details == b.Details;

    private static string Where(IReadOnlyList<PreviewTarget> targets)
    {
        var leaves = targets.Select(t => (t.ProjectUuid, t.Path)).Distinct().ToList();
        if (leaves.Count == 1)
        {
            return leaves[0].Path;
        }

        var products = targets.Select(t => t.Path.Split(ProductTree.PathSeparator)).Select(parts => parts.Length > 1 ? parts[^2] : parts[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return products.Count == 1 ? $"{leaves.Count} versions of {products[0]}" : $"{leaves.Count} projects";
    }

    private static string? Enum(string? value, IReadOnlyList<string> allowed, string name)
    {
        if (value is null)
        {
            return null;
        }

        var v = value.Trim().ToUpperInvariant().Replace(' ', '_').Replace('-', '_');
        return allowed.Contains(v) ? v : throw new ToolArgumentException($"Unknown {name} “{value}”. Allowed: {string.Join(", ", allowed)}.");
    }

    private sealed record FindingRequest(string Project, string Vulnerability, string? Component, string? Stamp);

    private static List<FindingRequest> FindingRequests(JsonElement? raw)
    {
        if (raw is not { ValueKind: JsonValueKind.Array } arr || arr.GetArrayLength() == 0)
        {
            throw new ToolArgumentException("Parameter “findings” is missing: a list of {project, vulnerability, component?, stamp?}.");
        }

        var list = new List<FindingRequest>();
        foreach (var e in arr.EnumerateArray())
        {
            string? S(string n) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString()!.Trim() : null;
            var project = S("project") ?? throw new ToolArgumentException("Every entry of “findings” needs “project”.");
            var vuln = S("vulnerability") ?? throw new ToolArgumentException("Every entry of “findings” needs “vulnerability”.");
            list.Add(new FindingRequest(project, vuln, S("component"), S("stamp")));
        }

        return list;
    }
}

/// <summary>An empty analysis for placeholders and change texts.</summary>
internal static class AnalysisValues2
{
    public static readonly AnalysisValuesSet Empty = new(AnalysisValues.NotSet, null, null, false, null);
}
