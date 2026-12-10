using System.Text.Json;
using DTrackMcp.Core.Infrastructure;

namespace DTrackMcp.Core.Hierarchy;

/// <summary>The applied product tree of one connection as saved in hierarchy\&lt;id&gt;.json.</summary>
public sealed class HierarchySnapshot
{
    public DateTimeOffset AppliedAt { get; set; }

    public List<ProjectNode> Projects { get; set; } = [];

    public ProductTree Tree() => new(Projects);
}

/// <summary>Kind of a difference between the applied tree and a rescan.</summary>
public enum HierarchyChangeKind
{
    New,
    Moved,
    Removed,
}

/// <param name="OldPath">Path before (moved, removed), null for new ones.</param>
/// <param name="NewPath">Path after (new, moved), null for removed ones.</param>
public sealed record HierarchyChange(HierarchyChangeKind Kind, string Uuid, string? OldPath, string? NewPath);

/// <summary>
/// Reads and writes the applied product tree. The server takes permission paths from it, so a project
/// moved in Dependency-Track keeps its applied path until the next "Apply"; projects not in it yet use
/// the live parent chain and inherit their parent's settings at once.
/// </summary>
public sealed class HierarchyStore(AppPaths paths)
{
    public HierarchySnapshot? Load(string connectionId)
    {
        var file = paths.HierarchyFile(connectionId);
        if (!File.Exists(file))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<HierarchySnapshot>(File.ReadAllText(file), Json.File);
        }
        catch (JsonException ex)
        {
            throw new ConfigurationException($"{Path.GetFileName(file)} is invalid: {ex.Message}", ex);
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void Save(string connectionId, IEnumerable<ProjectNode> projects, DateTimeOffset now)
    {
        Directory.CreateDirectory(paths.HierarchyDirectory);
        var snapshot = new HierarchySnapshot { AppliedAt = now, Projects = projects.Where(p => !p.IsPlaceholder).OrderBy(p => p.Uuid, StringComparer.Ordinal).ToList() };
        FileUtil.WriteAllTextAtomic(paths.HierarchyFile(connectionId), JsonSerializer.Serialize(snapshot, Json.File));
    }

    public void Delete(string connectionId)
    {
        var file = paths.HierarchyFile(connectionId);
        if (File.Exists(file))
        {
            File.Delete(file);
        }
    }

    /// <summary>New, moved and removed projects between the applied tree and a rescan.</summary>
    public static IReadOnlyList<HierarchyChange> Diff(ProductTree? applied, ProductTree live)
    {
        var changes = new List<HierarchyChange>();
        applied ??= ProductTree.Empty;
        foreach (var n in live.All.Where(n => !n.IsPlaceholder))
        {
            var old = applied.Find(n.Uuid);
            if (old is null || old.IsPlaceholder)
            {
                changes.Add(new(HierarchyChangeKind.New, n.Uuid, null, live.PathOf(n.Uuid)));
            }
            else if (!string.Equals(old.ParentUuid, n.ParentUuid, StringComparison.OrdinalIgnoreCase))
            {
                changes.Add(new(HierarchyChangeKind.Moved, n.Uuid, applied.PathOf(n.Uuid), live.PathOf(n.Uuid)));
            }
        }

        foreach (var n in applied.All.Where(n => !n.IsPlaceholder && live.Find(n.Uuid) is null or { IsPlaceholder: true }))
        {
            changes.Add(new(HierarchyChangeKind.Removed, n.Uuid, applied.PathOf(n.Uuid), null));
        }

        return changes.OrderBy(c => c.NewPath ?? c.OldPath, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
