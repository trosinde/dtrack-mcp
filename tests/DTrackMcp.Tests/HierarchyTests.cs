using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Hierarchy;

namespace DTrackMcp.Tests;

public sealed class HierarchyTests
{
    private static ProductTree Sample() => DTrackSession.BuildTree(FakeDTrack.Sample().Projects);

    [Fact]
    public void Tree_has_nodes_leaves_and_paths()
    {
        var tree = Sample();
        Assert.Equal(["Balances", "Lab Secret 1.0", "Pipettes"], tree.Roots.Select(r => r.Label));
        Assert.Equal("Balances / XPR / XPR 3.2", tree.PathOf(FakeDTrack.Xpr32));
        Assert.Equal(["XPR 3.2", "XPR 3.1", "XPR 3.0"], tree.ChildrenOf(FakeDTrack.Xpr).Select(n => n.Label));
        Assert.Equal(4, tree.LeavesUnder(FakeDTrack.Balances).Count);
        Assert.True(tree.IsLeaf(tree.Find(FakeDTrack.Secret)!));
        Assert.False(tree.IsLeaf(tree.Find(FakeDTrack.Xpr)!));
        Assert.Equal([FakeDTrack.Xpr32, FakeDTrack.Xpr, FakeDTrack.Balances], tree.Chain(FakeDTrack.Xpr32).Select(n => n.Uuid));
    }

    [Fact]
    public void Invisible_parents_become_placeholders_with_their_name()
    {
        var dt = FakeDTrack.Sample();
        var visible = dt.Projects.Where(p => p.Uuid is FakeDTrack.Xpr31 or FakeDTrack.Xpr32 or FakeDTrack.Rainin20)
            .Select(p => p.Uuid == FakeDTrack.Rainin20 ? p with { ParentName = "Pipettes" } : p).ToList();
        var tree = DTrackSession.BuildTree(visible);
        var xpr = tree.Find(FakeDTrack.Xpr)!;
        Assert.True(xpr.IsPlaceholder);
        Assert.Equal("(not visible)", xpr.Name);
        Assert.Equal("Pipettes", tree.Find(FakeDTrack.Pipettes)!.Name);
        Assert.Equal("(not visible) / XPR 3.2", tree.PathOf(FakeDTrack.Xpr32));
        Assert.Equal(3, tree.Leaves().Count);
        Assert.Empty(tree.Match("(not visible)"));
    }

    [Theory]
    [InlineData("XPR 3.2", FakeDTrack.Xpr32)]
    [InlineData("xpr / xpr 3.2", FakeDTrack.Xpr32)]
    [InlineData("Balances / XPR", FakeDTrack.Xpr)]
    [InlineData("Lab Secret", FakeDTrack.Secret)]
    [InlineData(FakeDTrack.Rainin20, FakeDTrack.Rainin20)]
    public void Match_finds_by_path_label_name_or_uuid(string reference, string uuid)
    {
        Assert.Equal(uuid, Assert.Single(Sample().Match(reference)).Uuid);
    }

    [Fact]
    public void Name_matches_the_node_and_versions_are_listed_newest_first()
    {
        var tree = Sample();
        Assert.Equal(FakeDTrack.Xpr, Assert.Single(tree.Match("XPR")).Uuid);
        Assert.Equal(["3.2", "3.1", "3.0"], tree.VersionsOf("XPR").Where(n => n.Version is not null).Select(n => n.Version));
        Assert.Empty(tree.Match("Nope"));
    }

    [Theory]
    [InlineData("3.10", "3.9", 1)]
    [InlineData("2.0.0", "2.0", 1)]
    [InlineData("1.2-rc1", "1.2", -1)]
    [InlineData(null, "1.0", -1)]
    public void Versions_compare_numerically(string? a, string? b, int sign)
    {
        Assert.Equal(sign, Math.Sign(VersionComparer.Instance.Compare(a, b)));
    }

    [Fact]
    public void Cycles_do_not_hang()
    {
        var tree = new ProductTree([new ProjectNode("a", "A", null, "b"), new ProjectNode("b", "B", null, "a")]);
        Assert.Equal(2, tree.Roots.Count);
        Assert.Equal(2, tree.Chain("a").Count);
    }

    [Fact]
    public void Snapshot_round_trips_and_diff_finds_new_moved_removed()
    {
        using var dir = new TempDir();
        var store = new HierarchyStore(dir.AppPaths);
        var tree = Sample();
        store.Save("c1", tree.All, DateTimeOffset.UnixEpoch);
        var applied = store.Load("c1")!;
        Assert.Equal(tree.Count, applied.Tree().Count);

        var dt = FakeDTrack.Sample();
        dt.Projects.RemoveAll(p => p.Uuid == FakeDTrack.Xsr10);
        var i = dt.Projects.FindIndex(p => p.Uuid == FakeDTrack.Secret);
        dt.Projects[i] = dt.Projects[i] with { ParentUuid = FakeDTrack.Pipettes };
        dt.Projects.Add(new DtProject("0b000000-0000-4000-8000-000000000033", "XPR", "3.3", FakeDTrack.Xpr, true, false, null, [], null));
        var changes = HierarchyStore.Diff(applied.Tree(), DTrackSession.BuildTree(dt.Projects));

        Assert.Equal(3, changes.Count);
        Assert.Contains(changes, c => c is { Kind: HierarchyChangeKind.New, NewPath: "Balances / XPR / XPR 3.3" });
        Assert.Contains(changes, c => c is { Kind: HierarchyChangeKind.Moved, OldPath: "Lab Secret 1.0", NewPath: "Pipettes / Lab Secret 1.0" });
        Assert.Contains(changes, c => c is { Kind: HierarchyChangeKind.Removed, OldPath: "Balances / XSR / XSR 1.0" });
        store.Delete("c1");
        Assert.Null(store.Load("c1"));
    }

    [Fact]
    public void Permissions_follow_the_applied_tree_until_a_move_is_applied()
    {
        var applied = Sample();
        var dt = FakeDTrack.Sample();
        var i = dt.Projects.FindIndex(p => p.Uuid == FakeDTrack.Xpr32);
        dt.Projects[i] = dt.Projects[i] with { ParentUuid = FakeDTrack.Pipettes };
        var view = new TreeView(DTrackSession.BuildTree(dt.Projects), applied, dt.Projects);

        var scope = view.Scope(FakeDTrack.Xpr32);
        Assert.Equal([FakeDTrack.Xpr32, FakeDTrack.Xpr, FakeDTrack.Balances], scope.Chain);
        Assert.Equal("Pipettes / XPR 3.2", scope.Path);

        // Not in the applied tree yet: the live chain applies.
        dt.Projects.Add(new DtProject("0b000000-0000-4000-8000-000000000033", "XPR", "3.3", FakeDTrack.Xpr, true, false, null, [], null));
        view = new TreeView(DTrackSession.BuildTree(dt.Projects), applied, dt.Projects);
        Assert.Equal(["0b000000-0000-4000-8000-000000000033", FakeDTrack.Xpr, FakeDTrack.Balances], view.Scope("0b000000-0000-4000-8000-000000000033").Chain);
    }
}
