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
        Assert.Equal(["Atlas", "Lab Secret 1.0", "Nova"], tree.Roots.Select(r => r.Label));
        Assert.Equal("Atlas / Alpha / Alpha 3.2", tree.PathOf(FakeDTrack.Alpha32));
        Assert.Equal(["Alpha 3.2", "Alpha 3.1", "Alpha 3.0"], tree.ChildrenOf(FakeDTrack.Alpha).Select(n => n.Label));
        Assert.Equal(4, tree.LeavesUnder(FakeDTrack.Atlas).Count);
        Assert.True(tree.IsLeaf(tree.Find(FakeDTrack.Secret)!));
        Assert.False(tree.IsLeaf(tree.Find(FakeDTrack.Alpha)!));
        Assert.Equal([FakeDTrack.Alpha32, FakeDTrack.Alpha, FakeDTrack.Atlas], tree.Chain(FakeDTrack.Alpha32).Select(n => n.Uuid));
    }

    [Fact]
    public void Invisible_parents_become_placeholders_with_their_name()
    {
        var dt = FakeDTrack.Sample();
        var visible = dt.Projects.Where(p => p.Uuid is FakeDTrack.Alpha31 or FakeDTrack.Alpha32 or FakeDTrack.Gamma20)
            .Select(p => p.Uuid == FakeDTrack.Gamma20 ? p with { ParentName = "Nova" } : p).ToList();
        var tree = DTrackSession.BuildTree(visible);
        var alpha = tree.Find(FakeDTrack.Alpha)!;
        Assert.True(alpha.IsPlaceholder);
        Assert.Equal("(not visible)", alpha.Name);
        Assert.Equal("Nova", tree.Find(FakeDTrack.Nova)!.Name);
        Assert.Equal("(not visible) / Alpha 3.2", tree.PathOf(FakeDTrack.Alpha32));
        Assert.Equal(3, tree.Leaves().Count);
        Assert.Empty(tree.Match("(not visible)"));
    }

    [Fact]
    public void Applied_snapshot_keeps_the_name_of_an_invisible_parent()
    {
        using var dir = new TempDir();
        var visible = FakeDTrack.Sample().Projects.Where(p => p.Uuid == FakeDTrack.Gamma20).Select(p => p with { ParentName = "Nova" }).ToList();
        var store = new HierarchyStore(dir.AppPaths);
        store.Save("c1", DTrackSession.BuildTree(visible).All, DateTimeOffset.UnixEpoch);
        var placeholder = store.Load("c1")!.Tree().Find(FakeDTrack.Nova)!;
        Assert.True(placeholder.IsPlaceholder);
        Assert.Equal("Nova", placeholder.Label);
    }

    [Theory]
    [InlineData("Alpha 3.2", FakeDTrack.Alpha32)]
    [InlineData("alpha / alpha 3.2", FakeDTrack.Alpha32)]
    [InlineData("Atlas / Alpha", FakeDTrack.Alpha)]
    [InlineData("Lab Secret", FakeDTrack.Secret)]
    [InlineData(FakeDTrack.Gamma20, FakeDTrack.Gamma20)]
    public void Match_finds_by_path_label_name_or_uuid(string reference, string uuid)
    {
        Assert.Equal(uuid, Assert.Single(Sample().Match(reference)).Uuid);
    }

    [Fact]
    public void Name_matches_the_node_and_versions_are_listed_newest_first()
    {
        var tree = Sample();
        Assert.Equal(FakeDTrack.Alpha, Assert.Single(tree.Match("Alpha")).Uuid);
        Assert.Equal(["3.2", "3.1", "3.0"], tree.VersionsOf("Alpha").Where(n => n.Version is not null).Select(n => n.Version));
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
        dt.Projects.RemoveAll(p => p.Uuid == FakeDTrack.Beta10);
        var i = dt.Projects.FindIndex(p => p.Uuid == FakeDTrack.Secret);
        dt.Projects[i] = dt.Projects[i] with { ParentUuid = FakeDTrack.Nova };
        dt.Projects.Add(new DtProject("0b000000-0000-4000-8000-000000000033", "Alpha", "3.3", FakeDTrack.Alpha, true, false, null, [], null));
        var changes = HierarchyStore.Diff(applied.Tree(), DTrackSession.BuildTree(dt.Projects));

        Assert.Equal(3, changes.Count);
        Assert.Contains(changes, c => c is { Kind: HierarchyChangeKind.New, NewPath: "Atlas / Alpha / Alpha 3.3" });
        Assert.Contains(changes, c => c is { Kind: HierarchyChangeKind.Moved, OldPath: "Lab Secret 1.0", NewPath: "Nova / Lab Secret 1.0" });
        Assert.Contains(changes, c => c is { Kind: HierarchyChangeKind.Removed, OldPath: "Atlas / Beta / Beta 1.0" });
        store.Delete("c1");
        Assert.Null(store.Load("c1"));
    }

    [Fact]
    public void Permissions_follow_the_applied_tree_until_a_move_is_applied()
    {
        var applied = Sample();
        var dt = FakeDTrack.Sample();
        var i = dt.Projects.FindIndex(p => p.Uuid == FakeDTrack.Alpha32);
        dt.Projects[i] = dt.Projects[i] with { ParentUuid = FakeDTrack.Nova };
        var view = new TreeView(DTrackSession.BuildTree(dt.Projects), applied, dt.Projects);

        var scope = view.Scope(FakeDTrack.Alpha32);
        Assert.Equal([FakeDTrack.Alpha32, FakeDTrack.Alpha, FakeDTrack.Atlas], scope.Chain);
        Assert.Equal("Nova / Alpha 3.2", scope.Path);

        // Not in the applied tree yet: the live chain applies.
        dt.Projects.Add(new DtProject("0b000000-0000-4000-8000-000000000033", "Alpha", "3.3", FakeDTrack.Alpha, true, false, null, [], null));
        view = new TreeView(DTrackSession.BuildTree(dt.Projects), applied, dt.Projects);
        Assert.Equal(["0b000000-0000-4000-8000-000000000033", FakeDTrack.Alpha, FakeDTrack.Atlas], view.Scope("0b000000-0000-4000-8000-000000000033").Chain);
    }
}
