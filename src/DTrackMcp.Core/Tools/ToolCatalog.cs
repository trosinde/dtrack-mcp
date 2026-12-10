using System.Text.Json.Nodes;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.Permissions;

namespace DTrackMcp.Core.Tools;

public static class ToolCatalog
{
    /// <summary>All tools, in the order they are usually used; the write tools (Phase 2) last.</summary>
    public static readonly IReadOnlyList<ToolDefinition> All =
    [
        SystemTools.ListConnections,
        SystemTools.Ping,
        SearchTools.GetVulnerability,
        SearchTools.FindAffected,
        SearchTools.FindComponent,
        FindingTools.GetHierarchy,
        FindingTools.GetProjectVersions,
        FindingTools.GetFindings,
        FindingTools.DiffFindings,
        PolicyTools.GetPolicyViolations,
        TriageReadTools.GetAnalysis,
        TriageReadTools.FindRelatedAnalyses,
        TriageWriteTools.SetAnalysis,
        TriageWriteTools.CopyAnalysis,
    ];

    public static ToolDefinition? Find(string name) => All.FirstOrDefault(t => t.Name == name);
}

public static class ToolListing
{
    /// <summary>
    /// Tools offered in tools/list. A tool blocked on every connection is left out; blocked on some
    /// connections or projects, its description names them. Schemas list the configured connection
    /// names and the severities the detected connections know.
    /// </summary>
    public static IReadOnlyList<ToolDefinition> Visible(PermissionSettings settings, IReadOnlyList<Connection> connections)
    {
        var result = new List<ToolDefinition>();
        foreach (var tool in ToolCatalog.All)
        {
            if (!tool.NeedsConnection || connections.Count == 0)
            {
                if (tool.Group == ToolGroup.System || PermissionEvaluator.Evaluate(tool, null, null, settings).Mode != PermissionMode.Blocked
                    || ProjectOverrides(tool, settings).Any(m => m != PermissionMode.Blocked))
                {
                    result.Add(tool with { InputSchema = Adapt(tool.InputSchema, connections) });
                }

                continue;
            }

            var blocked = connections.Where(i => BlockedEverywhere(tool, i, settings)).Select(i => i.Name).ToList();
            if (blocked.Count == connections.Count)
            {
                continue;
            }

            var blockedProjects = settings.Projects
                .Where(kv => connections.Any(i => kv.Key.StartsWith(i.Id + "/", StringComparison.Ordinal)))
                .Where(kv => kv.Value.Tools.TryGetValue(tool.Name, out var m) ? m == PermissionMode.Blocked : kv.Value.Groups.TryGetValue(tool.Group, out var g) && g == PermissionMode.Blocked)
                .Select(kv => kv.Value.Label ?? kv.Key[(kv.Key.IndexOf('/') + 1)..])
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Take(20)
                .ToList();

            var description = tool.Description;
            if (blocked.Count > 0)
            {
                description += $" Not available on connection(s): {string.Join(", ", blocked)}.";
            }

            if (blockedProjects.Count > 0 && !tool.IsWrite)
            {
                description += $" Not available for: {string.Join(", ", blockedProjects)}.";
            }

            result.Add(tool with { Description = description, InputSchema = Adapt(tool.InputSchema, connections) });
        }

        return result;
    }

    /// <summary>
    /// True when no project of the connection can run the tool: blocked on tool/group/connection level
    /// and no project entry overrides it.
    /// </summary>
    public static bool BlockedEverywhere(ToolDefinition tool, Connection connection, PermissionSettings settings)
    {
        var decision = PermissionEvaluator.Evaluate(tool, connection, null, settings);
        if (decision.Mode != PermissionMode.Blocked)
        {
            return false;
        }

        if (decision.Kind == PermissionBlockKind.NoRight)
        {
            // A missing right of the API key cannot be overridden by any project setting.
            return true;
        }

        return !settings.Projects
            .Where(kv => kv.Key.StartsWith(connection.Id + "/", StringComparison.Ordinal))
            .Any(kv => (kv.Value.Tools.TryGetValue(tool.Name, out var m) ? m : kv.Value.Groups.TryGetValue(tool.Group, out var g) ? g : PermissionMode.Blocked) != PermissionMode.Blocked);
    }

    private static IEnumerable<PermissionMode> ProjectOverrides(ToolDefinition tool, PermissionSettings settings) =>
        settings.Projects.Values.Select(v => v.Tools.TryGetValue(tool.Name, out var m) ? m : v.Groups.TryGetValue(tool.Group, out var g) ? g : PermissionMode.Blocked);

    /// <summary>Stable fingerprint to detect when list_changed must be sent.</summary>
    public static string Signature(IEnumerable<ToolDefinition> tools) =>
        string.Join("\n", tools.Select(t => t.Name + "|" + t.Description + "|" + t.InputSchema.ToJsonString()));

    internal static JsonObject Adapt(JsonObject schema, IReadOnlyList<Connection> connections)
    {
        var props = schema["properties"] as JsonObject;
        if (props is null || connections.Count == 0)
        {
            return schema;
        }

        var copy = (JsonObject)schema.DeepClone();
        props = (JsonObject)copy["properties"]!;
        if (props["connection"] is JsonObject connection)
        {
            var standard = connections.FirstOrDefault(i => i.IsDefault)?.Name ?? (connections.Count == 1 ? connections[0].Name : null);
            connection["description"] = $"Dependency-Track connection: {string.Join(", ", connections.Select(Describe))}." + (standard is null ? " Required: there is no default connection." : $" If omitted: {standard}.");
            connection["enum"] = new JsonArray(connections.Select(i => (JsonNode)i.Name).ToArray());
        }

        return copy;
    }

    private static string Describe(Connection i) =>
        i.Detected is { } d ? $"{i.Name} (Dependency-Track {d.Version})" : i.Name;
}

public static class ServerInstructions
{
    public static string Build(IReadOnlyList<Connection> connections)
    {
        var lines = new List<string>
        {
            "Dependency-Track MCP server: research, read and assess vulnerabilities (CVE, GHSA, OSV …) across all products the API key can see.",
            "Projects form a hierarchy (e.g. product family / product / release); nodes are parent projects, leaves hold the SBOM and the findings. Every result names the path, e.g. “Atlas / Alpha / Alpha 3.2”. A node as “project” covers all leaves under it. Start with dtrack_get_hierarchy to learn names and paths.",
            "Which products contain a vulnerability: dtrack_find_affected (aliases included). Without an ID: dtrack_find_component (exact name or purl).",
            "What is open in a release: dtrack_get_findings (state “open”), compare releases with dtrack_diff_findings.",
            "Assess: dtrack_get_analysis (note “stamp”), dtrack_find_related_analyses for the other versions; then dtrack_set_analysis or dtrack_copy_analysis – only where the user enabled it and only when the user asks: run with dryRun first, show the preview, then execute it with previewId. A justification is only allowed with NOT_AFFECTED; NOT_AFFECTED and FALSE_POSITIVE need details.",
        };

        if (connections.Count == 0)
        {
            lines.Add("No Dependency-Track connection is configured yet – ask the user to add one in DTrack MCP Manager.");
        }
        else
        {
            lines.Add("Connections: " + string.Join("; ", connections.Select(i =>
            {
                var caps = i.Detected?.Capabilities;
                var text = i.Name + (i.IsDefault || connections.Count == 1 ? " (default)" : "");
                if (caps is not null)
                {
                    text += $" – Dependency-Track {caps.Version}";
                    if (caps.UnsupportedReason is { } reason)
                    {
                        text += $" ({reason})";
                    }
                    else if (caps.Missing.Count > 0)
                    {
                        text += $", without {string.Join(", ", caps.Missing)}";
                    }
                }

                return text;
            })) + ".");
        }

        return string.Join("\n", lines);
    }
}
