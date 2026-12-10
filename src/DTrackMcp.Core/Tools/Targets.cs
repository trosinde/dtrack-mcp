using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Hierarchy;
using DTrackMcp.Core.Permissions;

namespace DTrackMcp.Core.Tools;

/// <summary>Projects one call covers after references were resolved and permissions applied.</summary>
/// <param name="Leaves">Allowed leaves (or projects), in tree order.</param>
/// <param name="Notes">Refused projects and other hints for the answer.</param>
internal sealed record TargetSet(TreeView Tree, IReadOnlyList<ProjectNode> Leaves, IReadOnlyList<string> Notes)
{
    public IReadOnlyList<string> Paths => Leaves.Select(l => Tree.PathOf(l.Uuid)).ToList();
}

/// <summary>Resolves project references ("Atlas / Alpha", "Alpha 3.2", a UUID) and applies permissions per project.</summary>
internal static class Targets
{
    /// <summary>
    /// One reference to a node or a leaf; a node covers all leaves under it. An ambiguous reference
    /// fails with the candidates' paths. Hidden or blocked leaves drop out and are named in the notes.
    /// </summary>
    public static async Task<TargetSet> LeavesAsync(ToolInvocation inv, string reference, bool activeOnly = false, Func<IReadOnlyList<ProjectScope>, Task<ProjectAuthorization>>? authorize = null)
    {
        var tree = await inv.DT.TreeAsync(inv.CancellationToken).ConfigureAwait(false);
        var node = Single(inv, tree, reference);
        var leaves = tree.Live.LeavesUnder(node.Uuid).Where(l => !activeOnly || l.Active).ToList();
        if (leaves.Count == 0)
        {
            throw new ToolArgumentException($"{tree.PathOf(node.Uuid)} has no {(activeOnly ? "active " : "")}project below it that the API key can see.");
        }

        return await AuthorizeAsync(inv, tree, leaves, authorize).ConfigureAwait(false);
    }

    /// <summary>Applies hidden flags and permission modes to the given projects.</summary>
    public static async Task<TargetSet> AuthorizeAsync(ToolInvocation inv, TreeView tree, IReadOnlyList<ProjectNode> projects, Func<IReadOnlyList<ProjectScope>, Task<ProjectAuthorization>>? authorize = null)
    {
        var max = Math.Max(1, inv.DT.Settings.MaxLeavesPerCall);
        if (projects.Count > max)
        {
            throw new ToolArgumentException($"The request covers {projects.Count} projects – more than {max} per call. Narrow it to a node further down (see dtrack_get_hierarchy).");
        }

        var notes = new List<string>();
        var scopes = projects.Select(p => tree.Scope(p.Uuid)).ToList();
        var auth = await (authorize ?? inv.Authorize)(scopes).ConfigureAwait(false);
        foreach (var (p, reason) in auth.Refused)
        {
            notes.Add($"{p.Path}: {reason}");
        }

        var allowed = new HashSet<string>(auth.Allowed.Select(a => a.Uuid), StringComparer.OrdinalIgnoreCase);
        var result = projects.Where(p => allowed.Contains(p.Uuid)).ToList();
        inv.Projects = result.Select(p => tree.PathOf(p.Uuid)).ToList();
        if (result.Count == 0)
        {
            var first = auth.Refused.FirstOrDefault();
            var why = first.Reason ?? "no project left";
            throw new ToolRefusedException(projects.Count == 1 ? $"{why}." : $"No project left: {string.Join("; ", notes.Take(5))}.",
                why.StartsWith("no access", StringComparison.Ordinal) ? "no access" : "blocked", Audit.AuditOutcome.Blocked);
        }

        return new TargetSet(tree, result, notes);
    }

    /// <summary>Exactly one project for a reference, or an error that lists the candidates.</summary>
    public static ProjectNode Single(ToolInvocation inv, TreeView tree, string reference)
    {
        var matches = tree.Live.Match(reference);
        if (matches.Count == 1)
        {
            return matches[0];
        }

        var connection = inv.DT.Connection.Name;
        if (matches.Count == 0)
        {
            var near = tree.Live.All.Where(n => !n.IsPlaceholder && n.Label.Contains(reference.Split('/').Last().Trim(), StringComparison.OrdinalIgnoreCase))
                .Take(10).Select(n => tree.PathOf(n.Uuid)).ToList();
            throw new ToolArgumentException($"No project “{reference}” on {connection}."
                + (near.Count > 0 ? $" Similar: {string.Join("; ", near)}." : " See dtrack_get_hierarchy for the names and paths."));
        }

        // The same name as node and versions below it: the node is meant ("Alpha" with children Alpha 3.1, Alpha 3.2).
        var parents = matches.Where(m => tree.Live.ChildrenOf(m.Uuid).Count > 0).ToList();
        if (parents.Count == 1 && matches.All(m => m == parents[0] || tree.Live.Chain(m.Uuid).Any(c => c.Uuid == parents[0].Uuid)))
        {
            return parents[0];
        }

        throw new ToolArgumentException($"“{reference}” is ambiguous on {connection}: {string.Join("; ", matches.Take(15).Select(m => $"{tree.PathOf(m.Uuid)} ({m.Uuid})"))}. Give the path or the UUID.");
    }

    /// <summary>Notes text for answers ("notes" array), null when empty.</summary>
    public static System.Text.Json.Nodes.JsonArray? NotesNode(IEnumerable<string> notes)
    {
        var list = notes.ToList();
        return list.Count == 0 ? null : Output.Strings(list);
    }
}
