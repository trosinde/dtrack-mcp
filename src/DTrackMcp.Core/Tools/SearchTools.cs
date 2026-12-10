using System.Text.Json.Nodes;
using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Hierarchy;

namespace DTrackMcp.Core.Tools;

/// <summary>Use case 1: which products and releases contain a vulnerability or a component.</summary>
internal static class SearchTools
{
    public static readonly ToolDefinition GetVulnerability = new(
        "dtrack_get_vulnerability",
        ToolGroup.Search,
        "Details of one vulnerability by ID (CVE-…, GHSA-…, OSV or other IDs; “SOURCE:ID” names the source): description, severity, CVSS v3/v4, EPSS, KEV, CWE, aliases, references, vulnerable and patched versions.",
        Schema.Create()
            .Str("id", "Vulnerability ID, e.g. CVE-2024-1234 or GHSA-xxxx-xxxx-xxxx.", required: true)
            .Connection()
            .Build(),
        GetVulnerabilityAsync);

    public static readonly ToolDefinition FindAffected = new(
        "dtrack_find_affected",
        ToolGroup.Search,
        "All projects and releases that contain a vulnerability, across all products the API key can see. Searches the aliases too (the same vulnerability is often listed as CVE in one place and GHSA in another). Per hit: path, version, component with version, the ID it was found under, analysis state, suppressed.",
        Schema.Create()
            .Str("id", "Vulnerability ID, e.g. CVE-2024-1234.", required: true)
            .Bool("includeAliases", "Also search under the aliases (default true).")
            .Bool("activeOnly", "Only active projects (default true).")
            .Connection()
            .Build(),
        FindAffectedAsync);

    public static readonly ToolDefinition FindComponent = new(
        "dtrack_find_component",
        ToolGroup.Search,
        "Projects and versions that contain a component, for cases without a vulnerability ID. Exact match on name (and group) or on the package URL; Dependency-Track 5 has no fuzzy search.",
        Schema.Create()
            .Str("name", "Component name, exact (case-insensitive), e.g. log4j-core.")
            .Str("group", "Component group / namespace, exact, e.g. org.apache.logging.log4j.")
            .Str("purl", "Package URL, e.g. pkg:maven/org.apache.logging.log4j/log4j-core@2.14.1 (without version: all versions).")
            .Str("version", "Only this component version.")
            .Bool("activeOnly", "Only active projects (default true).")
            .Connection()
            .Build(),
        FindComponentAsync);

    private static async Task<string> GetVulnerabilityAsync(ToolInvocation inv)
    {
        var id = inv.Args.RequiredString("id");
        await inv.AuthorizeConnection().ConfigureAwait(false);
        var vuln = await VulnLookup.ResolveAsync(inv.DT.Client, id, withAliases: true, inv.CancellationToken).ConfigureAwait(false);
        var v = vuln.Vulnerability ?? throw new ToolArgumentException($"{id} is not known on {inv.DT.Connection.Name} (tried {string.Join(", ", VulnSources.Candidates(id).Select(c => c.Source))}). Check the ID or give “SOURCE:ID”.");
        var body = new JsonObject
        {
            ["id"] = v.VulnId,
            ["source"] = v.Source,
            ["title"] = v.Title,
            ["severity"] = v.Severity,
            ["cvssV3"] = Score(v.CvssV3Score, v.CvssV3Vector),
            ["cvssV4"] = Score(v.CvssV4Score, v.CvssV4Vector),
            ["epss"] = Epss(v),
            ["kev"] = v.IsKev == true ? true : null,
            ["cwes"] = v.Cwes.Count == 0 ? null : Output.Strings(v.Cwes),
            ["aliases"] = v.Aliases.Count == 0 ? null : Output.Strings(v.Aliases.Select(a => $"{a.VulnId} ({a.Source})")),
            ["published"] = Output.Date(v.Published),
            ["updated"] = Output.Date(v.Updated),
            ["vulnerableVersions"] = v.VulnerableVersions,
            ["patchedVersions"] = v.PatchedVersions,
            ["description"] = v.Description,
            ["detail"] = v.Detail,
            ["recommendation"] = v.Recommendation,
            ["references"] = v.References,
            ["connection"] = inv.DT.Connection.Name,
        };
        return Output.Format($"{v.VulnId} ({v.Source}): {v.Severity ?? "severity unknown"}" + (v.Title is null ? "" : $" – {v.Title}"), body);
    }

    private static async Task<string> FindAffectedAsync(ToolInvocation inv)
    {
        var id = inv.Args.RequiredString("id");
        var aliases = !inv.Args.Has("includeAliases") || inv.Args.Bool("includeAliases");
        var activeOnly = !inv.Args.Has("activeOnly") || inv.Args.Bool("activeOnly");
        var ct = inv.CancellationToken;
        var client = inv.DT.Client;

        var vuln = await VulnLookup.ResolveAsync(client, id, aliases, ct).ConfigureAwait(false);
        var affected = new Dictionary<string, (DtAffectedProject Project, List<string> FoundAs)>(StringComparer.OrdinalIgnoreCase);
        foreach (var alias in vuln.Ids)
        {
            foreach (var p in await client.AffectedProjectsAsync(alias.Source, alias.VulnId, activeOnly, ct).ConfigureAwait(false))
            {
                if (!affected.TryGetValue(p.Uuid, out var entry))
                {
                    affected[p.Uuid] = entry = (p, []);
                }

                if (!entry.FoundAs.Contains(alias.VulnId, StringComparer.OrdinalIgnoreCase))
                {
                    entry.FoundAs.Add(alias.VulnId);
                }
            }
        }

        var idsText = string.Join(", ", vuln.Ids.Select(i => i.VulnId));
        if (affected.Count == 0)
        {
            await inv.AuthorizeConnection().ConfigureAwait(false);
            var unknown = vuln.Vulnerability is null ? $" {id} is not known on {inv.DT.Connection.Name}." : "";
            return Output.Format($"No project the API key can see contains {vuln.Display} (searched: {idsText}).{unknown}", new JsonObject
            {
                ["id"] = vuln.Display,
                ["searched"] = Output.Strings(vuln.Ids.Select(i => i.VulnId)),
                ["projects"] = 0,
                ["connection"] = inv.DT.Connection.Name,
            });
        }

        var tree = await inv.DT.TreeAsync(ct).ConfigureAwait(false);
        var nodes = affected.Keys.Select(u => tree.Live.Find(u)).OfType<ProjectNode>().ToList();
        var targets = await Targets.AuthorizeAsync(inv, tree, nodes).ConfigureAwait(false);

        var rows = await Task.WhenAll(targets.Leaves.Select(async leaf =>
        {
            var (project, foundAs) = affected[leaf.Uuid];
            var findings = await VulnLookup.FindingsAsync(client, leaf.Uuid, vuln, ct).ConfigureAwait(false);
            if (findings.Count == 0)
            {
                return new[] { Row(tree, leaf, project, null, foundAs[0]) };
            }

            return findings.Select(f => Row(tree, leaf, project, f, vuln.FoundAs(f.Vulnerability))).ToArray();
        })).ConfigureAwait(false);

        var list = rows.SelectMany(r => r).OrderBy(r => (string?)r["path"], StringComparer.OrdinalIgnoreCase).ToList();
        inv.FindingCount = list.Count;
        var products = targets.Leaves.Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var open = list.Count(r => r["state"]?.GetValue<string>() is AnalysisValues.NotSet or AnalysisValues.InTriage or null);
        var body = new JsonObject
        {
            ["id"] = vuln.Display,
            ["severity"] = vuln.Vulnerability?.Severity,
            ["searched"] = Output.Strings(vuln.Ids.Select(i => i.VulnId)),
            ["hits"] = Output.Array(list),
            ["notes"] = Targets.NotesNode(targets.Notes),
            ["connection"] = inv.DT.Connection.Name,
        };
        return Output.Format($"{vuln.Display}: {Output.Count(targets.Leaves.Count, "project")} in {Output.Count(products, "product")}, {Output.Count(list.Count, "finding")}, {open} not assessed (searched: {idsText}).", body);
    }

    private static JsonObject Row(TreeView tree, ProjectNode leaf, DtAffectedProject project, DtFinding? f, string foundAs) => new()
    {
        ["path"] = tree.PathOf(leaf.Uuid),
        ["project"] = leaf.Name,
        ["version"] = leaf.Version,
        ["uuid"] = leaf.Uuid,
        ["active"] = project.Active ? null : false,
        ["component"] = f?.Component.Display ?? (project.AffectedComponentUuids.Count > 0 ? string.Join(", ", project.AffectedComponentUuids) : null),
        ["foundAs"] = foundAs,
        ["state"] = f?.State,
        ["suppressed"] = f?.Analysis.Suppressed == true ? true : null,
        ["key"] = f?.Key,
    };

    private static async Task<string> FindComponentAsync(ToolInvocation inv)
    {
        var name = inv.Args.String("name");
        var group = inv.Args.String("group");
        var purl = inv.Args.String("purl");
        var version = inv.Args.String("version");
        var activeOnly = !inv.Args.Has("activeOnly") || inv.Args.Bool("activeOnly");
        if (name is null && purl is null)
        {
            throw new ToolArgumentException("Give “name” (optionally with “group”) or “purl”.");
        }

        if (purl is not null && !purl.StartsWith("pkg:", StringComparison.OrdinalIgnoreCase))
        {
            throw new ToolArgumentException("“purl” must be a package URL starting with “pkg:”, e.g. pkg:npm/lodash@4.17.21.");
        }

        var ct = inv.CancellationToken;
        var purlBase = purl is null ? null : StripPurl(purl, out _);
        version ??= purl is null ? null : PurlVersion(purl);
        var hits = await inv.DT.Client.FindComponentsAsync(purlBase is null ? name : null, purlBase is null ? group : null, purlBase, ct).ConfigureAwait(false);
        var exact = hits.Where(h =>
                (name is null || h.Component.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                && (group is null || string.Equals(h.Component.Group, group, StringComparison.OrdinalIgnoreCase))
                && (purlBase is null || (h.Component.Purl is { } p && StripPurl(p, out _).Equals(purlBase, StringComparison.OrdinalIgnoreCase)))
                && (version is null || string.Equals(h.Component.Version, version, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        var what = purl ?? (group is null ? name : $"{group}:{name}") + (version is null ? "" : "@" + version);
        if (exact.Count == 0)
        {
            await inv.AuthorizeConnection().ConfigureAwait(false);
            return Output.Format($"No project the API key can see contains {what}.", new JsonObject { ["component"] = what, ["projects"] = 0, ["connection"] = inv.DT.Connection.Name });
        }

        var tree = await inv.DT.TreeAsync(ct).ConfigureAwait(false);
        var nodes = exact.Select(h => tree.Live.Find(h.ProjectUuid)).OfType<ProjectNode>()
            .Where(n => !activeOnly || n.Active).DistinctBy(n => n.Uuid).ToList();
        if (nodes.Count == 0)
        {
            return Output.Format($"{what} is only in inactive projects (activeOnly=false shows them).", new JsonObject { ["component"] = what, ["connection"] = inv.DT.Connection.Name });
        }

        var targets = await Targets.AuthorizeAsync(inv, tree, nodes).ConfigureAwait(false);
        var allowed = targets.Leaves.Select(l => l.Uuid).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = exact.Where(h => allowed.Contains(h.ProjectUuid))
            .OrderBy(h => tree.PathOf(h.ProjectUuid), StringComparer.OrdinalIgnoreCase)
            .Select(h => (JsonNode)new JsonObject
            {
                ["path"] = tree.PathOf(h.ProjectUuid),
                ["project"] = h.ProjectName,
                ["version"] = h.ProjectVersion,
                ["uuid"] = h.ProjectUuid,
                ["component"] = h.Component.Display,
                ["purl"] = h.Component.Purl,
            }).ToList();
        var versions = exact.Where(h => allowed.Contains(h.ProjectUuid)).Select(h => h.Component.Version).Distinct().Count();
        return Output.Format($"{what}: in {Output.Count(allowed.Count, "project")} ({Output.Count(versions, "component version")}).", new JsonObject
        {
            ["component"] = what,
            ["hits"] = Output.Array(rows),
            ["notes"] = Targets.NotesNode(targets.Notes),
            ["connection"] = inv.DT.Connection.Name,
        });
    }

    /// <summary>purl without version, qualifiers and subpath: "pkg:maven/g/n".</summary>
    internal static string StripPurl(string purl, out string? version)
    {
        var p = purl.Split('#')[0].Split('?')[0];
        var at = p.LastIndexOf('@');
        var slash = p.LastIndexOf('/');
        version = at > slash && at > 0 ? Uri.UnescapeDataString(p[(at + 1)..]) : null;
        return at > slash && at > 0 ? p[..at] : p;
    }

    private static string? PurlVersion(string purl)
    {
        StripPurl(purl, out var v);
        return v;
    }

    internal static JsonObject? Score(double? score, string? vector) =>
        score is null && vector is null ? null : new JsonObject { ["score"] = score, ["vector"] = vector };

    internal static JsonObject? Epss(DtVulnerability v) =>
        v.EpssScore is null ? null : new JsonObject { ["score"] = Math.Round(v.EpssScore.Value, 5), ["percentile"] = v.EpssPercentile is null ? null : Math.Round(v.EpssPercentile.Value, 4) };
}
