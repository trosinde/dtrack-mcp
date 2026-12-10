using System.Text.Json.Nodes;
using DTrackMcp.Core.DTrack;

namespace DTrackMcp.Core.Tools;

/// <summary>Policy violations, read only; the server never sets an analysis of a violation.</summary>
internal static class PolicyTools
{
    public static readonly ToolDefinition GetPolicyViolations = new(
        "dtrack_get_policy_violations",
        ToolGroup.Policies,
        "Policy violations of a leaf or of all leaves under a node: component, policy and condition, type (LICENSE, SECURITY, OPERATIONAL), level (INFO, WARN, FAIL) and the existing analysis. Read only. Pages with “page”.",
        Schema.Create()
            .Project("project", "Leaf or node: path, “name version” or UUID.", required: true)
            .StrArray("type", "Types to include.", "LICENSE", "SECURITY", "OPERATIONAL")
            .StrArray("level", "Levels to include.", "INFO", "WARN", "FAIL")
            .Bool("includeSuppressed", "Include suppressed violations (default false).")
            .Page()
            .Connection()
            .Build(),
        GetViolationsAsync);

    private static async Task<string> GetViolationsAsync(ToolInvocation inv)
    {
        var reference = inv.Args.RequiredString("project");
        var types = Upper(inv.Args.StringList("type"));
        var levels = Upper(inv.Args.StringList("level"));
        var includeSuppressed = inv.Args.Bool("includeSuppressed");
        var page = inv.Args.IntOr("page", 1);
        var ct = inv.CancellationToken;

        var targets = await Targets.LeavesAsync(inv, reference).ConfigureAwait(false);
        var tree = targets.Tree;
        var lists = await Task.WhenAll(targets.Leaves.Select(async l => (Leaf: l, Items: await inv.DT.Client.ViolationsAsync(l.Uuid, includeSuppressed, ct).ConfigureAwait(false)))).ConfigureAwait(false);
        var all = lists.SelectMany(x => x.Items.Select(v => (x.Leaf, V: v)))
            .Where(x => types.Count == 0 || types.Contains(x.V.Type.ToUpperInvariant()))
            .Where(x => levels.Count == 0 || levels.Contains((x.V.State ?? "").ToUpperInvariant()))
            .OrderBy(x => Rank(x.V.State)).ThenBy(x => x.V.Policy, StringComparer.OrdinalIgnoreCase).ThenBy(x => tree.PathOf(x.Leaf.Uuid), StringComparer.OrdinalIgnoreCase)
            .ToList();

        var size = Math.Max(1, inv.DT.Settings.FindingsPageSize);
        var pages = Math.Max(1, (all.Count + size - 1) / size);
        if (page > pages)
        {
            throw new ToolArgumentException($"Page {page} does not exist – there {(pages == 1 ? "is 1 page" : $"are {pages} pages")}.");
        }

        var several = targets.Leaves.Count > 1;
        var rows = all.Skip((page - 1) * size).Take(size).Select(x => (JsonNode)new JsonObject
        {
            ["path"] = several ? tree.PathOf(x.Leaf.Uuid) : null,
            ["component"] = x.V.Component?.Display,
            ["policy"] = x.V.Policy,
            ["condition"] = x.V.Condition,
            ["type"] = x.V.Type,
            ["level"] = x.V.State,
            ["analysis"] = x.V.AnalysisState is null or "NOT_SET" ? null : x.V.AnalysisState,
            ["suppressed"] = x.V.Suppressed ? true : null,
            ["since"] = Output.Date(x.V.Timestamp),
        }).ToList();
        inv.FindingCount = all.Count;

        var byLevel = all.GroupBy(x => x.V.State ?? "?").OrderBy(g => Rank(g.Key)).Select(g => $"{g.Count()} {g.Key}");
        var where = several ? $"{reference} ({Output.Count(targets.Leaves.Count, "leaf", "leaves")})" : tree.PathOf(targets.Leaves[0].Uuid);
        var summary = all.Count == 0 ? $"{where}: no policy violations match." : $"{where}: {Output.Count(all.Count, "violation")} ({string.Join(", ", byLevel)})" + (pages > 1 ? $", page {page} of {pages}." : ".");
        return Output.Format(summary, new JsonObject
        {
            ["path"] = several ? null : tree.PathOf(targets.Leaves[0].Uuid),
            ["violations"] = Output.Array(rows),
            ["total"] = all.Count,
            ["page"] = pages > 1 ? page : null,
            ["nextPage"] = page < pages ? page + 1 : null,
            ["notes"] = Targets.NotesNode(targets.Notes),
            ["connection"] = inv.DT.Connection.Name,
        });
    }

    private static HashSet<string> Upper(IReadOnlyList<string> values) => values.Select(v => v.ToUpperInvariant()).ToHashSet();

    private static int Rank(string? level) => level?.ToUpperInvariant() switch
    {
        "FAIL" => 0,
        "WARN" => 1,
        "INFO" => 2,
        _ => 3,
    };
}
