using System.Text.Json.Nodes;
using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Hierarchy;

namespace DTrackMcp.Core.Tools;

/// <summary>Use case 2: the hierarchy, versions and findings per product or release.</summary>
internal static class FindingTools
{
    internal static readonly string[] FindingFields = ["title", "cvss", "epss", "kev", "cwes", "aliases", "details", "suppressed", "purl", "uuids"];

    public static readonly ToolDefinition GetHierarchy = new(
        "dtrack_get_hierarchy",
        ToolGroup.Findings,
        "The product hierarchy as Dependency-Track holds it (e.g. product family → product → release): nodes are parent projects, leaves hold the SBOM and the findings. Per leaf: version, active, last SBOM import, findings per severity. Start here to learn names and paths.",
        Schema.Create()
            .Project("node", "Start at this node (path, “name version”, name or UUID). If omitted: the whole tree.")
            .Int("depth", "Levels to show below the start (default: all).", minimum: 1)
            .Str("name", "Only nodes and leaves whose name contains this text (their parents are kept for the path).")
            .Str("tag", "Only leaves with this tag.")
            .Bool("activeOnly", "Only active projects (default false).")
            .Connection()
            .Build(),
        GetHierarchyAsync);

    public static readonly ToolDefinition GetProjectVersions = new(
        "dtrack_get_project_versions",
        ToolGroup.Findings,
        "All versions of a product (projects with the same name) or all leaves under a node, newest first, with active yes/no, latest flag, last SBOM import and findings per severity.",
        Schema.Create()
            .Project("project", "Product name (e.g. Alpha), a node path or a UUID.", required: true)
            .Connection()
            .Build(),
        GetProjectVersionsAsync);

    public static readonly ToolDefinition GetFindings = new(
        "dtrack_get_findings",
        ToolGroup.Findings,
        "Findings (vulnerability in a component) of a leaf or of all leaves under a node, sorted by severity and EPSS. By default only key, vulnerability, component, severity and analysis state; more with “fields”, the full analysis with dtrack_get_analysis. Pages with “page”.",
        Schema.Create()
            .Project("project", "Leaf or node: path (“Atlas / Alpha / Alpha 3.2”), “name version”, or UUID.", required: true)
            .Severities()
            .StrArray("state", "Analysis states to include (several allowed). “open” = NOT_SET and IN_TRIAGE.", ["open", .. AnalysisValues.States])
            .Bool("includeSuppressed", "Include suppressed findings (default false).")
            .StrArray("fields", "Extra fields per finding.", FindingFields)
            .Page()
            .Connection()
            .Build(),
        GetFindingsAsync);

    public static readonly ToolDefinition DiffFindings = new(
        "dtrack_diff_findings",
        ToolGroup.Findings,
        "Compares the findings of two leaves, e.g. release 3.1 and 3.2: new, gone and unchanged findings (same vulnerability in the same component, any component version); for unchanged ones whether the analysis state and suppression match.",
        Schema.Create()
            .Project("from", "The older leaf (path, “name version” or UUID).", required: true)
            .Project("to", "The newer leaf.", required: true)
            .Bool("includeSuppressed", "Include suppressed findings (default true).")
            .Connection()
            .Build(),
        DiffFindingsAsync);

    private static async Task<string> GetHierarchyAsync(ToolInvocation inv)
    {
        var tree = await inv.DT.TreeAsync(inv.CancellationToken).ConfigureAwait(false);
        var connection = inv.DT.Connection;
        var depth = inv.Args.Int("depth");
        var nameFilter = inv.Args.String("name");
        var tag = inv.Args.String("tag");
        var activeOnly = inv.Args.Bool("activeOnly");

        IReadOnlyList<ProjectNode> starts = inv.Args.String("node") is { } nodeRef ? [Targets.Single(inv, tree, nodeRef)] : tree.Live.Roots;
        starts = starts.Where(s => !connection.IsHidden(tree.Scope(s.Uuid).Chain)).ToList();

        // Permission: the leaves shown must be allowed for this tool (one approval for all Ask leaves).
        var leaves = starts.SelectMany(s => tree.Live.LeavesUnder(s.Uuid)).DistinctBy(l => l.Uuid)
            .Where(l => !connection.IsHidden(tree.Scope(l.Uuid).Chain)).ToList();
        HashSet<string> allowed;
        var notes = new List<string>();
        if (leaves.Count == 0)
        {
            await inv.AuthorizeConnection().ConfigureAwait(false);
            allowed = [];
        }
        else
        {
            var auth = await inv.Authorize(leaves.Select(l => tree.Scope(l.Uuid)).ToList()).ConfigureAwait(false);
            allowed = auth.Allowed.Select(a => a.Uuid).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (auth.Refused.Count > 0)
            {
                notes.Add($"{Output.Count(auth.Refused.Count, "leaf", "leaves")} left out (blocked or not visible).");
            }
        }

        bool LeafShown(ProjectNode l) => allowed.Contains(l.Uuid) && (!activeOnly || l.Active)
            && (tag is null || l.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase));

        bool NameHit(ProjectNode n) => nameFilter is null || n.Name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase);

        var shownLeaves = 0;
        JsonObject? Render(ProjectNode n, int level, bool ancestorHit)
        {
            if (connection.IsHidden(n.Uuid))
            {
                return null;
            }

            var hit = ancestorHit || NameHit(n);
            if (tree.Live.IsLeaf(n))
            {
                if (!LeafShown(n) || !hit)
                {
                    return null;
                }

                shownLeaves++;
                var p = tree.Project(n.Uuid);
                return new JsonObject
                {
                    ["name"] = n.Label,
                    ["uuid"] = n.Uuid,
                    ["active"] = n.Active ? null : false,
                    ["latest"] = p?.IsLatest == true ? true : null,
                    ["lastBomImport"] = Output.Date(n.LastBomImport),
                    ["findings"] = Counts(p?.Metrics),
                    ["tags"] = n.Tags.Count == 0 ? null : Output.Strings(n.Tags),
                };
            }

            var children = new List<JsonNode>();
            if (depth is null || level < depth)
            {
                children.AddRange(tree.Live.ChildrenOf(n.Uuid).Select(c => Render(c, level + 1, hit)).OfType<JsonObject>());
                if (children.Count == 0)
                {
                    return null;
                }
            }
            else
            {
                var under = tree.Live.LeavesUnder(n.Uuid).Where(l => LeafShown(l) && (hit || NameHit(l))).ToList();
                if (under.Count == 0)
                {
                    return null;
                }

                shownLeaves += under.Count;
                return new JsonObject { ["name"] = n.Label, ["uuid"] = n.Uuid, ["placeholder"] = n.IsPlaceholder ? true : null, ["leaves"] = under.Count };
            }

            return new JsonObject
            {
                ["name"] = n.Label,
                ["uuid"] = n.IsPlaceholder ? null : n.Uuid,
                ["placeholder"] = n.IsPlaceholder ? true : null,
                ["children"] = Output.Array(children),
            };
        }

        var rendered = starts.Select(s => Render(s, 0, false)).OfType<JsonObject>().ToList();
        if (inv.Args.String("node") is not null && starts.Count == 1)
        {
            foreach (var r in rendered)
            {
                r["path"] = tree.PathOf(starts[0].Uuid);
            }
        }

        inv.Projects = inv.Args.String("node") is null ? [] : starts.Select(s => tree.PathOf(s.Uuid)).ToList();
        if (tree.Live.All.Any(n => n.IsPlaceholder))
        {
            notes.Add("“placeholder”: a parent the API key cannot see, shown so the path is complete.");
        }

        var summary = $"{Output.Count(shownLeaves, "leaf", "leaves")} under {Output.Count(rendered.Count, "root", "roots")} on {connection.Name}.";
        return Output.Format(summary, new JsonObject
        {
            ["tree"] = Output.Array(rendered),
            ["notes"] = Targets.NotesNode(notes),
            ["connection"] = connection.Name,
        });
    }

    private static async Task<string> GetProjectVersionsAsync(ToolInvocation inv)
    {
        var reference = inv.Args.RequiredString("project");
        var tree = await inv.DT.TreeAsync(inv.CancellationToken).ConfigureAwait(false);
        IReadOnlyList<ProjectNode> versions;
        var byName = tree.Live.VersionsOf(reference);
        if (byName.Count > 0 && byName.All(v => tree.Live.IsLeaf(v)))
        {
            versions = byName;
        }
        else
        {
            var node = Targets.Single(inv, tree, reference);
            versions = tree.Live.LeavesUnder(node.Uuid).OrderByDescending(n => n.Version, VersionComparer.Instance).ThenByDescending(n => n.LastBomImport).ToList();
        }

        var targets = await Targets.AuthorizeAsync(inv, tree, versions).ConfigureAwait(false);
        var rows = targets.Leaves.Select(n =>
        {
            var p = tree.Project(n.Uuid);
            return (JsonNode)new JsonObject
            {
                ["path"] = tree.PathOf(n.Uuid),
                ["version"] = n.Version,
                ["uuid"] = n.Uuid,
                ["active"] = n.Active,
                ["latest"] = p?.IsLatest == true ? true : null,
                ["lastBomImport"] = Output.Date(n.LastBomImport),
                ["findings"] = Counts(p?.Metrics),
            };
        }).ToList();
        var active = targets.Leaves.Count(l => l.Active);
        return Output.Format($"{reference}: {Output.Count(rows.Count, "version")} ({active} active), newest first.", new JsonObject
        {
            ["versions"] = Output.Array(rows),
            ["notes"] = Targets.NotesNode(targets.Notes),
            ["connection"] = inv.DT.Connection.Name,
        });
    }

    private static async Task<string> GetFindingsAsync(ToolInvocation inv)
    {
        var reference = inv.Args.RequiredString("project");
        var severities = inv.Args.StringList("severity").Select(s => s.ToUpperInvariant()).ToHashSet();
        var states = ParseStates(inv.Args.StringList("state"));
        var includeSuppressed = inv.Args.Bool("includeSuppressed");
        var fields = inv.Args.StringList("fields").Select(f => f.ToLowerInvariant()).ToHashSet();
        var unknownFields = fields.Where(f => !FindingFields.Contains(f)).ToList();
        if (unknownFields.Count > 0)
        {
            throw new ToolArgumentException($"Unknown field(s) {string.Join(", ", unknownFields)}. Allowed: {string.Join(", ", FindingFields)}.");
        }

        var page = inv.Args.IntOr("page", 1);
        var ct = inv.CancellationToken;
        var targets = await Targets.LeavesAsync(inv, reference).ConfigureAwait(false);
        var tree = targets.Tree;
        var lists = await Task.WhenAll(targets.Leaves.Select(l => inv.DT.Client.FindingsAsync(l.Uuid, includeSuppressed, null, ct))).ConfigureAwait(false);
        var all = lists.SelectMany(l => l)
            .Where(f => severities.Count == 0 || severities.Contains((f.Vulnerability.Severity ?? "UNASSIGNED").ToUpperInvariant()))
            .Where(f => states.Count == 0 || states.Contains(f.State))
            .OrderBy(f => AnalysisValues.SeverityRank(f.Vulnerability.Severity))
            .ThenByDescending(f => f.Vulnerability.EpssScore ?? -1)
            .ThenBy(f => f.Vulnerability.VulnId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => tree.PathOf(f.ProjectUuid), StringComparer.OrdinalIgnoreCase)
            .ToList();

        var size = Math.Max(1, inv.DT.Settings.FindingsPageSize);
        var pages = Math.Max(1, (all.Count + size - 1) / size);
        if (page > pages)
        {
            throw new ToolArgumentException($"Page {page} does not exist – there {(pages == 1 ? "is 1 page" : $"are {pages} pages")}.");
        }

        var several = targets.Leaves.Count > 1;
        var rows = all.Skip((page - 1) * size).Take(size).Select(f => (JsonNode)FindingRow(f, tree, several, fields)).ToList();
        inv.FindingCount = all.Count;

        var bySeverity = all.GroupBy(f => (f.Vulnerability.Severity ?? "UNASSIGNED").ToUpperInvariant())
            .OrderBy(g => AnalysisValues.SeverityRank(g.Key)).Select(g => $"{g.Count()} {g.Key.ToLowerInvariant()}");
        var where = several ? $"{reference} ({Output.Count(targets.Leaves.Count, "leaf", "leaves")})" : tree.PathOf(targets.Leaves[0].Uuid);
        var summary = all.Count == 0
            ? $"{where}: no findings match."
            : $"{where}: {Output.Count(all.Count, "finding")} ({string.Join(", ", bySeverity)})" + (pages > 1 ? $", page {page} of {pages}." : ".");
        return Output.Format(summary, new JsonObject
        {
            ["path"] = several ? null : tree.PathOf(targets.Leaves[0].Uuid),
            ["findings"] = Output.Array(rows),
            ["total"] = all.Count,
            ["page"] = pages > 1 ? page : null,
            ["nextPage"] = page < pages ? page + 1 : null,
            ["notes"] = Targets.NotesNode(targets.Notes),
            ["connection"] = inv.DT.Connection.Name,
        });
    }

    internal static JsonObject FindingRow(DtFinding f, TreeView tree, bool withPath, IReadOnlySet<string> fields)
    {
        var v = f.Vulnerability;
        var row = new JsonObject
        {
            ["key"] = f.Key,
            ["path"] = withPath ? tree.PathOf(f.ProjectUuid) : null,
            ["vulnerability"] = v.VulnId,
            ["component"] = f.Component.Display,
            ["severity"] = v.Severity,
            ["state"] = f.State,
        };
        if (fields.Contains("title"))
        {
            row["title"] = v.Title;
        }

        if (fields.Contains("cvss"))
        {
            row["cvssV3"] = v.CvssV3Score;
            row["cvssV4"] = v.CvssV4Score;
        }

        if (fields.Contains("epss"))
        {
            row["epss"] = SearchTools.Epss(v);
        }

        if (fields.Contains("kev"))
        {
            row["kev"] = v.IsKev;
        }

        if (fields.Contains("cwes"))
        {
            row["cwes"] = v.Cwes.Count == 0 ? null : Output.Strings(v.Cwes);
        }

        if (fields.Contains("aliases"))
        {
            row["aliases"] = v.Aliases.Count == 0 ? null : Output.Strings(v.Aliases.Select(a => a.VulnId));
        }

        if (fields.Contains("details"))
        {
            row["details"] = f.Analysis.Details;
        }

        if (fields.Contains("suppressed") || f.Analysis.Suppressed)
        {
            row["suppressed"] = f.Analysis.Suppressed;
        }

        if (fields.Contains("purl"))
        {
            row["purl"] = f.Component.Purl;
        }

        if (fields.Contains("uuids"))
        {
            row["projectUuid"] = f.ProjectUuid;
            row["componentUuid"] = f.Component.Uuid;
            row["vulnerabilityUuid"] = v.Uuid;
        }

        return row;
    }

    private static async Task<string> DiffFindingsAsync(ToolInvocation inv)
    {
        var ct = inv.CancellationToken;
        var tree = await inv.DT.TreeAsync(ct).ConfigureAwait(false);
        var from = Leaf(inv, tree, inv.Args.RequiredString("from"));
        var to = Leaf(inv, tree, inv.Args.RequiredString("to"));
        if (from.Uuid == to.Uuid)
        {
            throw new ToolArgumentException("“from” and “to” are the same project.");
        }

        var includeSuppressed = !inv.Args.Has("includeSuppressed") || inv.Args.Bool("includeSuppressed");
        var targets = await Targets.AuthorizeAsync(inv, tree, [from, to]).ConfigureAwait(false);
        if (targets.Leaves.Count < 2)
        {
            throw new ToolRefusedException($"Both projects are needed: {string.Join("; ", targets.Notes)}.", "blocked", Audit.AuditOutcome.Blocked);
        }

        var a = await inv.DT.Client.FindingsAsync(from.Uuid, includeSuppressed, null, ct).ConfigureAwait(false);
        var b = await inv.DT.Client.FindingsAsync(to.Uuid, includeSuppressed, null, ct).ConfigureAwait(false);
        static string Match(DtFinding f) => $"{f.Vulnerability.Source}|{f.Vulnerability.VulnId}|{f.Component.Group}|{f.Component.Name}".ToUpperInvariant();
        var left = a.GroupBy(Match).ToDictionary(g => g.Key, g => g.First());
        var right = b.GroupBy(Match).ToDictionary(g => g.Key, g => g.First());

        JsonObject Brief(DtFinding f) => new()
        {
            ["vulnerability"] = f.Vulnerability.VulnId,
            ["component"] = f.Component.Display,
            ["severity"] = f.Vulnerability.Severity,
            ["state"] = f.State,
            ["suppressed"] = f.Analysis.Suppressed ? true : null,
            ["key"] = f.Key,
        };

        static IEnumerable<T> Sorted<T>(IEnumerable<T> items, Func<T, DtFinding> f) =>
            items.OrderBy(x => AnalysisValues.SeverityRank(f(x).Vulnerability.Severity)).ThenBy(x => f(x).Vulnerability.VulnId, StringComparer.OrdinalIgnoreCase);

        var added = Sorted(right.Where(kv => !left.ContainsKey(kv.Key)).Select(kv => kv.Value), f => f).Select(f => (JsonNode)Brief(f)).ToList();
        var gone = Sorted(left.Where(kv => !right.ContainsKey(kv.Key)).Select(kv => kv.Value), f => f).Select(f => (JsonNode)Brief(f)).ToList();
        var same = Sorted(left.Where(kv => right.ContainsKey(kv.Key)).Select(kv => (Old: kv.Value, New: right[kv.Key])), p => p.New).ToList();
        var differing = same.Count(p => p.Old.State != p.New.State || p.Old.Analysis.Suppressed != p.New.Analysis.Suppressed);
        var unchanged = same.Select(p => (JsonNode)new JsonObject
        {
            ["vulnerability"] = p.New.Vulnerability.VulnId,
            ["component"] = p.Old.Component.Version == p.New.Component.Version ? p.New.Component.Display : $"{p.Old.Component.Display} → {p.New.Component.Version}",
            ["severity"] = p.New.Vulnerability.Severity,
            ["stateFrom"] = p.Old.State,
            ["stateTo"] = p.New.State,
            ["suppressedFrom"] = p.Old.Analysis.Suppressed ? true : null,
            ["suppressedTo"] = p.New.Analysis.Suppressed ? true : null,
            ["sameAnalysis"] = p.Old.State == p.New.State && p.Old.Analysis.Suppressed == p.New.Analysis.Suppressed,
            ["keyFrom"] = p.Old.Key,
            ["keyTo"] = p.New.Key,
        }).ToList();

        inv.FindingCount = a.Count + b.Count;
        var fromPath = tree.PathOf(from.Uuid);
        var toPath = tree.PathOf(to.Uuid);
        return Output.Format($"{fromPath} → {toPath}: {added.Count} new, {gone.Count} gone, {same.Count} unchanged ({differing} with a different analysis).", new JsonObject
        {
            ["from"] = fromPath,
            ["to"] = toPath,
            ["new"] = Output.Array(added),
            ["gone"] = Output.Array(gone),
            ["unchanged"] = Output.Array(unchanged),
            ["notes"] = Targets.NotesNode(["Analysis compared by state and suppression; justification and details with dtrack_get_analysis."]),
            ["connection"] = inv.DT.Connection.Name,
        });
    }

    internal static ProjectNode Leaf(ToolInvocation inv, TreeView tree, string reference)
    {
        var n = Targets.Single(inv, tree, reference);
        if (!tree.Live.IsLeaf(n))
        {
            var leaves = tree.Live.LeavesUnder(n.Uuid);
            throw new ToolArgumentException($"{tree.PathOf(n.Uuid)} is a node, not a single release. Leaves below it: {string.Join("; ", leaves.Take(10).Select(l => tree.PathOf(l.Uuid)))}{(leaves.Count > 10 ? " …" : "")}.");
        }

        return n;
    }

    internal static HashSet<string> ParseStates(IReadOnlyList<string> requested)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in requested)
        {
            var u = s.ToUpperInvariant().Replace(' ', '_');
            if (u == "OPEN")
            {
                result.Add(AnalysisValues.NotSet);
                result.Add(AnalysisValues.InTriage);
            }
            else if (AnalysisValues.States.Contains(u))
            {
                result.Add(u);
            }
            else
            {
                throw new ToolArgumentException($"Unknown state “{s}”. Allowed: open, {string.Join(", ", AnalysisValues.States)}.");
            }
        }

        return result;
    }

    internal static JsonObject? Counts(SeverityCounts? m) => m is null ? null : new JsonObject
    {
        ["critical"] = m.Critical == 0 ? null : m.Critical,
        ["high"] = m.High == 0 ? null : m.High,
        ["medium"] = m.Medium == 0 ? null : m.Medium,
        ["low"] = m.Low == 0 ? null : m.Low,
        ["unassigned"] = m.Unassigned == 0 ? null : m.Unassigned,
        ["total"] = m.Total,
    };
}
