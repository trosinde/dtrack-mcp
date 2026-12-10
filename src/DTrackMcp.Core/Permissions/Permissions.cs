using System.Text.Json;
using System.Text.Json.Serialization;
using DTrackMcp.Core.Infrastructure;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.Tools;

namespace DTrackMcp.Core.Permissions;

/// <summary>Order matters: a higher value is more restrictive.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PermissionMode>))]
public enum PermissionMode
{
    /// <summary>Allowed – runs immediately.</summary>
    Allowed = 0,

    /// <summary>Ask – needs approval per call.</summary>
    Ask = 1,

    /// <summary>Blocked – refused; when blocked everywhere not even offered to the AI.</summary>
    Blocked = 2,
}

/// <summary>Modes set on one level (a connection or a project of the hierarchy).</summary>
public sealed class ScopeModes
{
    public Dictionary<ToolGroup, PermissionMode> Groups { get; set; } = [];

    public Dictionary<string, PermissionMode> Tools { get; set; } = [];

    /// <summary>Path of the project when the mode was set ("Balances / XPR"), for messages and the Manager.</summary>
    public string? Label { get; set; }

    [JsonIgnore]
    public bool IsEmpty => Groups.Count == 0 && Tools.Count == 0;

    public ScopeModes Clone() => new() { Groups = new(Groups), Tools = new(Tools), Label = Label };

    public bool TryGet(ToolDefinition tool, out PermissionMode mode, out bool perTool)
    {
        if (Tools.TryGetValue(tool.Name, out mode))
        {
            perTool = true;
            return true;
        }

        perTool = false;
        return Groups.TryGetValue(tool.Group, out mode);
    }
}

/// <summary>Where a mode came from – for hints in the Manager ("inherited" is shown pale) and messages.</summary>
public enum ModeSource
{
    Default,
    Group,
    Tool,
    ConnectionGroup,
    ConnectionTool,

    /// <summary>Set on a parent node of the project (inherited).</summary>
    NodeGroup,
    NodeTool,

    /// <summary>Set on the project itself.</summary>
    ProjectGroup,
    ProjectTool,
}

/// <summary>A project as the permission check sees it: its UUID, its path and the UUIDs from it up to the root.</summary>
public sealed record ProjectScope(string Uuid, string Path, IReadOnlyList<string> Chain)
{
    public static ProjectScope From(Hierarchy.ProductTree tree, string uuid) =>
        new(uuid, tree.PathOf(uuid), tree.Chain(uuid).Select(n => n.Uuid).DefaultIfEmpty(uuid).ToList());
}

/// <summary>
/// Content of permissions.json: Group → Tool → Connection → every level of the product hierarchy → leaf;
/// on connection, node and leaf per group or per tool.
/// </summary>
public sealed class PermissionSettings
{
    public Dictionary<ToolGroup, PermissionMode> Groups { get; set; } = [];

    public Dictionary<string, PermissionMode> Tools { get; set; } = [];

    /// <summary>Connection ID → modes.</summary>
    public Dictionary<string, ScopeModes> Connections { get; set; } = [];

    /// <summary>"connectionId/projectUuid" → modes (nodes and leaves alike).</summary>
    public Dictionary<string, ScopeModes> Projects { get; set; } = [];

    public PermissionSettings Clone() => new()
    {
        Groups = new(Groups),
        Tools = new(Tools),
        Connections = Connections.ToDictionary(kv => kv.Key, kv => kv.Value.Clone()),
        Projects = Projects.ToDictionary(kv => kv.Key, kv => kv.Value.Clone()),
    };

    public ScopeModes ForConnection(string id) => Connections.TryGetValue(id, out var m) ? m : Connections[id] = new ScopeModes();

    public ScopeModes ForProject(string connectionId, string uuid) =>
        Projects.TryGetValue(ProjectKey(connectionId, uuid), out var m) ? m : Projects[ProjectKey(connectionId, uuid)] = new ScopeModes();

    public static string ProjectKey(string connectionId, string uuid) => connectionId + "/" + uuid.ToLowerInvariant();

    /// <summary>Project entries of one connection: UUID → modes.</summary>
    public IEnumerable<(string Uuid, ScopeModes Modes)> ProjectsOf(string connectionId) =>
        Projects.Where(kv => kv.Key.StartsWith(connectionId + "/", StringComparison.Ordinal))
            .Select(kv => (kv.Key[(connectionId.Length + 1)..], kv.Value));

    /// <summary>Read groups Allowed, Triage write Blocked (switched on per product); a group missing in a saved file gets this default too.</summary>
    public static PermissionMode DefaultFor(ToolGroup group) =>
        group.IsWrite() ? PermissionMode.Blocked : PermissionMode.Allowed;
}

/// <param name="Reason">Text for blocked or ask decisions, null when allowed.</param>
public sealed record PermissionDecision(PermissionMode Mode, string? Reason, PermissionBlockKind Kind = PermissionBlockKind.None);

public enum PermissionBlockKind
{
    None,
    Global,
    Connection,
    Project,
    NotVisible,

    /// <summary>The API key lacks the right in Dependency-Track (connection test).</summary>
    NoRight,
}

public static class PermissionEvaluator
{
    /// <summary>
    /// Mode from the hierarchy: the deepest set level wins – the project itself, then each parent node
    /// up to the root (per tool before per group on each level), then connection+tool, connection+group,
    /// tool, group, default. System is always Allowed.
    /// </summary>
    public static (PermissionMode Mode, ModeSource Source, string? SetOn) Resolve(PermissionSettings s, ToolDefinition tool, string? connectionId, IReadOnlyList<string>? chain)
    {
        if (tool.Group == ToolGroup.System)
        {
            return (PermissionMode.Allowed, ModeSource.Default, null);
        }

        if (connectionId is not null && chain is not null)
        {
            for (var i = 0; i < chain.Count; i++)
            {
                if (s.Projects.TryGetValue(PermissionSettings.ProjectKey(connectionId, chain[i]), out var pm) && pm.TryGet(tool, out var m, out var perTool))
                {
                    var source = i == 0 ? (perTool ? ModeSource.ProjectTool : ModeSource.ProjectGroup) : (perTool ? ModeSource.NodeTool : ModeSource.NodeGroup);
                    return (m, source, chain[i]);
                }
            }
        }

        if (connectionId is not null && s.Connections.TryGetValue(connectionId, out var cm) && cm.TryGet(tool, out var c, out var cTool))
        {
            return (c, cTool ? ModeSource.ConnectionTool : ModeSource.ConnectionGroup, null);
        }

        if (s.Tools.TryGetValue(tool.Name, out var t))
        {
            return (t, ModeSource.Tool, null);
        }

        return s.Groups.TryGetValue(tool.Group, out var g) ? (g, ModeSource.Group, null) : (PermissionSettings.DefaultFor(tool.Group), ModeSource.Default, null);
    }

    /// <summary>Mode of a whole group at a level (the "Group" rows of the Manager): project chain, connection, global, default.</summary>
    public static (PermissionMode Mode, ModeSource Source) ResolveGroup(PermissionSettings s, ToolGroup group, string? connectionId, IReadOnlyList<string>? chain)
    {
        if (group == ToolGroup.System)
        {
            return (PermissionMode.Allowed, ModeSource.Default);
        }

        if (connectionId is not null && chain is not null)
        {
            for (var i = 0; i < chain.Count; i++)
            {
                if (s.Projects.TryGetValue(PermissionSettings.ProjectKey(connectionId, chain[i]), out var pm) && pm.Groups.TryGetValue(group, out var m))
                {
                    return (m, i == 0 ? ModeSource.ProjectGroup : ModeSource.NodeGroup);
                }
            }
        }

        if (connectionId is not null && s.Connections.TryGetValue(connectionId, out var cm) && cm.Groups.TryGetValue(group, out var c))
        {
            return (c, ModeSource.ConnectionGroup);
        }

        return s.Groups.TryGetValue(group, out var g) ? (g, ModeSource.Group) : (PermissionSettings.DefaultFor(group), ModeSource.Default);
    }

    /// <summary>
    /// Effective mode: the most restrictive of the levels, the API key's rights and visibility
    /// (Blocked before Ask before Allowed). A mode can only restrict, never extend Dependency-Track's own rights.
    /// </summary>
    public static PermissionDecision Evaluate(ToolDefinition tool, Connection? connection, ProjectScope? project, PermissionSettings s)
    {
        if (tool.Group == ToolGroup.System)
        {
            return new(PermissionMode.Allowed, null);
        }

        var (mode, source, _) = Resolve(s, tool, connection?.Id, project?.Chain);

        if (connection is not null)
        {
            if (project is not null && connection.IsHidden(project.Chain))
            {
                return new(PermissionMode.Blocked, $"no access – {project.Path} is marked not visible", PermissionBlockKind.NotVisible);
            }

            if (connection.Rights is { } rights)
            {
                var where = project?.Path ?? $"connection {connection.Name}";
                if (rights.Value(DtPermissions.ViewPortfolio) == RightValue.No)
                {
                    return new(PermissionMode.Blocked, $"no access – the API key of {connection.Name} lacks {DtPermissions.ViewPortfolio}", PermissionBlockKind.NoRight);
                }

                if (DtPermissions.RequiredFor(tool.Group) is { } needed && rights.Value(needed) == RightValue.No)
                {
                    return new(PermissionMode.Blocked, $"Blocked for {where} (the API key lacks {needed})", PermissionBlockKind.NoRight);
                }
            }
        }

        if (mode == PermissionMode.Blocked)
        {
            return source switch
            {
                ModeSource.ProjectGroup or ModeSource.ProjectTool or ModeSource.NodeGroup or ModeSource.NodeTool => new(PermissionMode.Blocked, $"Blocked for {project!.Path}", PermissionBlockKind.Project),
                ModeSource.ConnectionGroup or ModeSource.ConnectionTool when tool.IsWrite && project is not null => new(PermissionMode.Blocked, $"Blocked for {project.Path} ({ToolGroup.TriageWrite.Display()} not switched on)", PermissionBlockKind.Connection),
                ModeSource.ConnectionGroup or ModeSource.ConnectionTool => new(PermissionMode.Blocked, $"Blocked for connection {connection!.Name}", PermissionBlockKind.Connection),
                _ when tool.IsWrite && project is not null => new(PermissionMode.Blocked, $"Blocked for {project.Path} ({ToolGroup.TriageWrite.Display()} not switched on)", PermissionBlockKind.Global),
                _ when project is not null => new(PermissionMode.Blocked, $"Blocked for {project.Path}", PermissionBlockKind.Global),
                _ => new(PermissionMode.Blocked, "Tool blocked", PermissionBlockKind.Global),
            };
        }

        return mode == PermissionMode.Ask
            ? new(PermissionMode.Ask, "Approval required")
            : new(PermissionMode.Allowed, null);
    }
}

/// <summary>Reads and writes permissions.json; re-reads when the file changed.</summary>
public sealed class PermissionStore(AppPaths paths)
{
    private readonly object _gate = new();
    private PermissionSettings _cache = new();
    private (DateTime, long)? _stamp;

    public string FilePath => paths.PermissionsFile;

    public PermissionSettings Get()
    {
        lock (_gate)
        {
            var fi = new FileInfo(FilePath);
            (DateTime, long)? stamp = fi.Exists ? (fi.LastWriteTimeUtc, fi.Length) : null;
            if (stamp != _stamp)
            {
                _cache = Read();
                _stamp = stamp;
            }

            return _cache.Clone();
        }
    }

    public void Save(PermissionSettings settings)
    {
        FileUtil.WithMutex($@"Local\DTrackMcp-permissions-{paths.RootHash}", () =>
        {
            lock (_gate)
            {
                var clean = settings.Clone();
                clean.Groups.Remove(ToolGroup.System);
                foreach (var key in clean.Connections.Where(kv => kv.Value.IsEmpty).Select(kv => kv.Key).ToList())
                {
                    clean.Connections.Remove(key);
                }

                foreach (var key in clean.Projects.Where(kv => kv.Value.IsEmpty).Select(kv => kv.Key).ToList())
                {
                    clean.Projects.Remove(key);
                }

                paths.EnsureCreated();
                FileUtil.WriteAllTextAtomic(FilePath, JsonSerializer.Serialize(clean, Json.File));
                _stamp = null;
            }
        });
    }

    public void Update(Action<PermissionSettings> change)
    {
        var s = Get();
        change(s);
        Save(s);
    }

    private PermissionSettings Read()
    {
        if (!File.Exists(FilePath))
        {
            return new PermissionSettings();
        }

        try
        {
            return JsonSerializer.Deserialize<PermissionSettings>(File.ReadAllText(FilePath), Json.File) ?? new();
        }
        catch (JsonException ex)
        {
            throw new ConfigurationException($"permissions.json is invalid: {ex.Message}", ex);
        }
    }
}
