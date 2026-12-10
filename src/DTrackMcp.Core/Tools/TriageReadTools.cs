using System.Text.Json.Nodes;
using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Hierarchy;

namespace DTrackMcp.Core.Tools;

/// <summary>Use case 3, reading: the analysis of a finding and the same vulnerability in other versions.</summary>
internal static class TriageReadTools
{
    public static readonly ToolDefinition GetAnalysis = new(
        "dtrack_get_analysis",
        ToolGroup.TriageRead,
        "The full analysis of a vulnerability in one release: state, justification, response, details, suppressed, the complete comment history with time and author, and “stamp” (pass it to dtrack_set_analysis as overwrite protection). Several components with the same vulnerability are listed one by one.",
        Schema.Create()
            .Project("project", "The leaf (release): path, “name version” or UUID.", required: true)
            .Str("vulnerability", "Vulnerability ID (CVE, GHSA …) or the finding key from dtrack_get_findings.", required: true)
            .Str("component", "Only this component (name, group:name, purl or UUID) when several are affected.")
            .Connection()
            .Build(),
        GetAnalysisAsync);

    public static readonly ToolDefinition FindRelatedAnalyses = new(
        "dtrack_find_related_analyses",
        ToolGroup.TriageRead,
        "The same vulnerability in all versions of a product (projects with the same name) or in all leaves under a node: per version the component and the current analysis. Use it before copying an analysis.",
        Schema.Create()
            .Str("vulnerability", "Vulnerability ID (CVE, GHSA …).", required: true)
            .Project("project", "Product name (e.g. Alpha), a node path or UUID.", required: true)
            .Connection()
            .Build(),
        FindRelatedAsync);

    private static async Task<string> GetAnalysisAsync(ToolInvocation inv)
    {
        var ct = inv.CancellationToken;
        var tree = await inv.DT.TreeAsync(ct).ConfigureAwait(false);
        var leaf = FindingTools.Leaf(inv, tree, inv.Args.RequiredString("project"));
        var targets = await Targets.AuthorizeAsync(inv, tree, [leaf]).ConfigureAwait(false);
        var findings = await ResolveFindingsAsync(inv, leaf.Uuid, inv.Args.RequiredString("vulnerability"), inv.Args.String("component")).ConfigureAwait(false);
        var path = tree.PathOf(leaf.Uuid);
        var items = await Task.WhenAll(findings.Select(async f =>
        {
            var a = await inv.DT.Client.GetAnalysisAsync(leaf.Uuid, f.Component.Uuid, f.Vulnerability.Uuid, ct).ConfigureAwait(false);
            return (JsonNode)AnalysisNode(f, a, withComments: true);
        })).ConfigureAwait(false);
        inv.FindingCount = items.Length;
        var first = findings[0];
        var summary = items.Length == 1
            ? $"{path}: {first.Vulnerability.VulnId} in {first.Component.Display} – {((JsonObject)items[0])["state"]}."
            : $"{path}: {first.Vulnerability.VulnId} in {items.Length} components.";
        return Output.Format(summary, new JsonObject
        {
            ["path"] = path,
            ["projectUuid"] = leaf.Uuid,
            ["analyses"] = Output.Array(items),
            ["notes"] = Targets.NotesNode(targets.Notes),
            ["connection"] = inv.DT.Connection.Name,
        });
    }

    private static async Task<string> FindRelatedAsync(ToolInvocation inv)
    {
        var ct = inv.CancellationToken;
        var id = inv.Args.RequiredString("vulnerability");
        var reference = inv.Args.RequiredString("project");
        var tree = await inv.DT.TreeAsync(ct).ConfigureAwait(false);
        var versions = Versions(inv, tree, reference);
        var targets = await Targets.AuthorizeAsync(inv, tree, versions).ConfigureAwait(false);
        var vuln = await VulnLookup.ResolveAsync(inv.DT.Client, id, withAliases: true, ct).ConfigureAwait(false);

        var rows = await Task.WhenAll(targets.Leaves.Select(async leaf =>
        {
            var findings = await VulnLookup.FindingsAsync(inv.DT.Client, leaf.Uuid, vuln, ct).ConfigureAwait(false);
            if (findings.Count == 0)
            {
                return new JsonNode[] { new JsonObject { ["path"] = tree.PathOf(leaf.Uuid), ["version"] = leaf.Version, ["present"] = false } };
            }

            var list = new List<JsonNode>();
            foreach (var f in findings)
            {
                var a = await inv.DT.Client.GetAnalysisAsync(leaf.Uuid, f.Component.Uuid, f.Vulnerability.Uuid, ct).ConfigureAwait(false);
                var node = AnalysisNode(f, a, withComments: false);
                node.Insert(0, "path", tree.PathOf(leaf.Uuid));
                node.Insert(1, "version", leaf.Version);
                list.Add(node);
            }

            return list.ToArray();
        })).ConfigureAwait(false);

        var flat = rows.SelectMany(r => r).ToList();
        var present = flat.Count(r => r["present"] is null);
        inv.FindingCount = present;
        var assessed = flat.Count(r => AnalysisValues.IsAssessed(r["state"]?.GetValue<string>()));
        return Output.Format($"{vuln.Display} in {reference}: present in {present} of {Output.Count(targets.Leaves.Count, "version")}, {assessed} assessed.", new JsonObject
        {
            ["vulnerability"] = vuln.Display,
            ["searched"] = Output.Strings(vuln.Ids.Select(i => i.VulnId)),
            ["versions"] = Output.Array(flat),
            ["notes"] = Targets.NotesNode(targets.Notes),
            ["connection"] = inv.DT.Connection.Name,
        });
    }

    /// <summary>Versions of a product by name, or the leaves under a node, newest first.</summary>
    internal static IReadOnlyList<ProjectNode> Versions(ToolInvocation inv, TreeView tree, string reference)
    {
        var byName = tree.Live.VersionsOf(reference);
        if (byName.Count > 0 && byName.All(tree.Live.IsLeaf))
        {
            return byName;
        }

        var node = Targets.Single(inv, tree, reference);
        return tree.Live.LeavesUnder(node.Uuid).OrderByDescending(n => n.Version, VersionComparer.Instance).ToList();
    }

    /// <summary>
    /// Findings of one leaf for a vulnerability ID or a finding key ("componentUuid:vulnerabilityUuid"),
    /// optionally narrowed to one component. Fails with a clear message when there is none.
    /// </summary>
    internal static async Task<IReadOnlyList<DtFinding>> ResolveFindingsAsync(ToolInvocation inv, string leafUuid, string vulnerability, string? component)
    {
        var ct = inv.CancellationToken;
        IReadOnlyList<DtFinding> findings;
        var parts = vulnerability.Split(':');
        if (parts.Length == 2 && Guid.TryParse(parts[0], out _) && Guid.TryParse(parts[1], out _))
        {
            var all = await inv.DT.Client.FindingsAsync(leafUuid, includeSuppressed: true, null, ct).ConfigureAwait(false);
            findings = all.Where(f => f.Key.Equals(vulnerability, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        else
        {
            var vuln = await VulnLookup.ResolveAsync(inv.DT.Client, vulnerability, withAliases: true, ct).ConfigureAwait(false);
            findings = await VulnLookup.FindingsAsync(inv.DT.Client, leafUuid, vuln, ct).ConfigureAwait(false);
        }

        if (component is not null)
        {
            findings = findings.Where(f => ComponentMatches(f.Component, component)).ToList();
        }

        if (findings.Count == 0)
        {
            throw new ToolArgumentException($"{vulnerability} is not a finding of this project{(component is null ? "" : $" in component {component}")} (suppressed findings included). See dtrack_get_findings.");
        }

        return findings;
    }

    internal static bool ComponentMatches(DtComponent c, string reference)
    {
        var r = reference.Trim();
        return c.Uuid.Equals(r, StringComparison.OrdinalIgnoreCase)
            || c.Name.Equals(r, StringComparison.OrdinalIgnoreCase)
            || c.Display.Equals(r, StringComparison.OrdinalIgnoreCase)
            || $"{c.Group}:{c.Name}".Equals(r, StringComparison.OrdinalIgnoreCase)
            || (c.Purl is { } p && (p.Equals(r, StringComparison.OrdinalIgnoreCase) || SearchTools.StripPurl(p, out _).Equals(SearchTools.StripPurl(r, out _), StringComparison.OrdinalIgnoreCase)));
    }

    internal static JsonObject AnalysisNode(DtFinding f, DtAnalysis a, bool withComments) => new()
    {
        ["key"] = f.Key,
        ["vulnerability"] = f.Vulnerability.VulnId,
        ["component"] = f.Component.Display,
        ["severity"] = f.Vulnerability.Severity,
        ["state"] = a.State,
        ["justification"] = a.Justification,
        ["response"] = a.Response,
        ["details"] = a.Details,
        ["suppressed"] = a.Suppressed,
        ["comments"] = withComments && a.Comments.Count > 0
            ? Output.Array(a.Comments.Select(c => (JsonNode)new JsonObject { ["time"] = Output.Date(c.Time), ["by"] = c.Commenter, ["text"] = c.Text }))
            : null,
        ["commentCount"] = !withComments && a.Comments.Count > 0 ? a.Comments.Count : null,
        ["stamp"] = a.Stamp,
    };
}
