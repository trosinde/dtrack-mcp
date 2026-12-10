using DTrackMcp.Core;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.Hierarchy;

namespace DTrackMcp.Manager.Core.Services;

/// <summary>Result of a rescan: the live tree and how it differs from the applied one.</summary>
public sealed record HierarchyScan(ProductTree Live, IReadOnlyList<HierarchyChange> Changes, DateTimeOffset ScannedAt);

/// <summary>
/// The product tree per connection for the Manager. The applied tree (hierarchy\&lt;id&gt;.json) is what
/// permissions and paths use; a rescan reads the live tree (GET only) and shows the differences until
/// the user applies them.
/// </summary>
public sealed class HierarchyCatalog(AppPaths paths, ConnectionTester tester, TimeProvider? time = null)
{
    private readonly HierarchyStore _store = new(paths);
    private readonly Dictionary<string, HierarchyScan> _scans = [];
    private readonly Lock _gate = new();
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>The applied tree; null when never applied (or the file is unreadable).</summary>
    public HierarchySnapshot? Applied(string connectionId)
    {
        try
        {
            return _store.Load(connectionId);
        }
        catch (ConfigurationException)
        {
            return null;
        }
    }

    /// <summary>The applied tree, else the last scan, else empty.</summary>
    public ProductTree TreeOf(string connectionId) =>
        Applied(connectionId)?.Tree() ?? LastScan(connectionId)?.Live ?? ProductTree.Empty;

    public HierarchyScan? LastScan(string connectionId)
    {
        lock (_gate)
        {
            return _scans.GetValueOrDefault(connectionId);
        }
    }

    /// <summary>Remembers the tree of a connection test (Connections page, setup wizard).</summary>
    public HierarchyScan Remember(string connectionId, ConnectionTestResult result)
    {
        var scan = new HierarchyScan(result.Tree, result.Changes, _time.GetUtcNow());
        lock (_gate)
        {
            _scans[connectionId] = scan;
        }

        return scan;
    }

    /// <summary>Reads the live tree (and the key's rights) without applying it.</summary>
    public async Task<(HierarchyScan? Scan, string? Error)> RescanAsync(Connection connection, CancellationToken ct = default)
    {
        var result = await tester.TestAsync(connection, persist: true, applyHierarchy: false, ct: ct).ConfigureAwait(false);
        return result.Ok ? (Remember(connection.Id, result), null) : (null, result.Error);
    }

    /// <summary>Applies the last scan: permissions and paths follow the new tree from now on.</summary>
    public bool Apply(string connectionId)
    {
        var scan = LastScan(connectionId);
        if (scan is null)
        {
            return false;
        }

        _store.Save(connectionId, scan.Live.All, _time.GetUtcNow());
        lock (_gate)
        {
            _scans[connectionId] = scan with { Changes = [] };
        }

        return true;
    }

    /// <summary>Applies a tree directly (first test of a new connection).</summary>
    public void ApplyTree(string connectionId, ProductTree tree)
    {
        _store.Save(connectionId, tree.All, _time.GetUtcNow());
        lock (_gate)
        {
            _scans[connectionId] = new HierarchyScan(tree, [], _time.GetUtcNow());
        }
    }

    public void Forget(string connectionId)
    {
        lock (_gate)
        {
            _scans.Remove(connectionId);
        }

        _store.Delete(connectionId);
    }
}
