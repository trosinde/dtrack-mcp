namespace DTrackMcp.Tests;

/// <summary>The read tools against the in-memory sample portfolio.</summary>
public sealed class ToolTests
{
    [Fact]
    public async Task Get_vulnerability_returns_severity_and_aliases()
    {
        using var h = new Harness();
        var (summary, body) = await h.Ok("dtrack_get_vulnerability", new { id = FakeDTrack.Log4Shell });
        Assert.StartsWith("CVE-2021-44228 (NVD): CRITICAL", summary);
        Assert.Contains("GHSA-jfh8-c2jp-5v3q", body.ToJsonString());
    }

    [Fact]
    public async Task Find_affected_lists_leaves_and_follows_aliases()
    {
        using var h = new Harness();
        var (summary, body) = await h.Ok("dtrack_find_affected", new { id = FakeDTrack.Log4Shell });
        Assert.StartsWith("CVE-2021-44228", summary);
        var json = body.ToJsonString();
        Assert.Contains("Alpha 3.1", json);
        Assert.Contains("Lab Secret 1.0", json);
        Assert.DoesNotContain("Alpha 3.0", json); // inactive

        var (ghsaSummary, ghsaBody) = await h.Ok("dtrack_find_affected", new { id = FakeDTrack.LodashGhsa });
        Assert.DoesNotContain("No project", ghsaSummary);
        Assert.Contains("lodash", ghsaBody.ToJsonString());
    }

    [Fact]
    public async Task Find_affected_refuses_hidden_projects()
    {
        using var h = new Harness(configure: c => c.HiddenProjects = [FakeDTrack.Secret]);
        var (_, body) = await h.Ok("dtrack_find_affected", new { id = FakeDTrack.Log4Shell });
        Assert.Contains("Lab Secret 1.0: no access", body["notes"]!.ToJsonString());
        Assert.DoesNotContain(h.DT.Calls, c => c.Contains(FakeDTrack.Secret, StringComparison.Ordinal) && c.StartsWith("findings", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Find_component_by_name()
    {
        using var h = new Harness();
        var (summary, _) = await h.Ok("dtrack_find_component", new { name = "log4j-core" });
        Assert.Contains("log4j-core", summary);
        Assert.Contains("project", summary);
    }

    [Fact]
    public async Task Hierarchy_shows_the_tree_with_paths()
    {
        using var h = new Harness();
        var (_, body) = await h.Ok("dtrack_get_hierarchy");
        var json = body.ToJsonString();
        Assert.Contains("Atlas", json);
        Assert.Contains("Alpha 3.2", json);
        Assert.Contains("Gamma 2.0", json);
        var (_, alpha) = await h.Ok("dtrack_get_hierarchy", new { node = "Atlas / Alpha" });
        Assert.DoesNotContain("Gamma", alpha.ToJsonString());
    }

    [Fact]
    public async Task Project_versions_newest_first()
    {
        using var h = new Harness();
        var (summary, body) = await h.Ok("dtrack_get_project_versions", new { project = "Alpha" });
        Assert.Contains("3 versions (2 active)", summary);
        var json = body.ToJsonString();
        Assert.True(json.IndexOf("3.2", StringComparison.Ordinal) < json.IndexOf("3.0", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Findings_of_a_leaf_and_of_a_node()
    {
        using var h = new Harness();
        var (summary, body) = await h.Ok("dtrack_get_findings", new { project = "Alpha 3.2" });
        Assert.Contains(FakeDTrack.Log4j44832, body.ToJsonString());
        Assert.Contains("Alpha 3.2", summary);

        var (_, node) = await h.Ok("dtrack_get_findings", new { project = "Atlas / Alpha" });
        Assert.Contains("Alpha 3.1", node.ToJsonString());
    }

    [Fact]
    public async Task Findings_filter_by_state()
    {
        using var h = new Harness();
        var (_, body) = await h.Ok("dtrack_get_findings", new { project = "Alpha 3.1", state = new[] { "NOT_AFFECTED" } });
        var json = body.ToJsonString();
        Assert.Contains(FakeDTrack.Log4j44832, json);
        Assert.DoesNotContain(FakeDTrack.Log4Shell, json);
    }

    [Fact]
    public async Task Unknown_project_suggests_similar_ones()
    {
        using var h = new Harness();
        var text = await h.Error("dtrack_get_findings", new { project = "Alpha 9.9" });
        Assert.StartsWith("No project “Alpha 9.9” on PROD.", text);
    }

    [Fact]
    public async Task Name_of_a_node_means_the_node()
    {
        using var h = new Harness();
        var (summary, _) = await h.Ok("dtrack_get_findings", new { project = "Alpha" });
        Assert.StartsWith("Alpha (3 leaves)", summary);
    }

    [Fact]
    public async Task Diff_between_releases()
    {
        using var h = new Harness();
        var (summary, _) = await h.Ok("dtrack_diff_findings", new { from = "Alpha 3.1", to = "Alpha 3.2" });
        Assert.Matches(@"Alpha 3\.1 → .*Alpha 3\.2: \d+ new, \d+ gone, \d+ unchanged", summary);
        Assert.DoesNotContain("0 new, 0 gone", summary);
    }

    [Fact]
    public async Task Policy_violations_of_a_leaf()
    {
        using var h = new Harness();
        var (_, body) = await h.Ok("dtrack_get_policy_violations", new { project = "Alpha 3.1" });
        Assert.Contains("No critical vulnerabilities", body.ToJsonString());
        var (_, node) = await h.Ok("dtrack_get_policy_violations", new { project = "Atlas / Alpha", type = new[] { "LICENSE" } });
        Assert.Contains("Approved licenses", node.ToJsonString());
        Assert.DoesNotContain("No critical vulnerabilities", node.ToJsonString());
    }

    [Fact]
    public async Task Analysis_carries_a_stamp_and_comments()
    {
        using var h = new Harness();
        var (summary, body) = await h.Ok("dtrack_get_analysis", new { project = "Alpha 3.1", vulnerability = FakeDTrack.Log4j44832 });
        Assert.Contains("NOT_AFFECTED", summary + body.ToJsonString());
        Assert.Matches("\"stamp\":\"[0-9a-f]{12}\"", body.ToJsonString());
    }

    [Fact]
    public async Task Related_analyses_over_all_versions()
    {
        using var h = new Harness();
        var (summary, _) = await h.Ok("dtrack_find_related_analyses", new { vulnerability = FakeDTrack.Log4j44832, project = "Alpha" });
        Assert.Contains("present in 3 of 3 versions", summary);
    }

    [Fact]
    public async Task Read_tools_never_write()
    {
        using var h = new Harness();
        await h.Ok("dtrack_get_findings", new { project = "Alpha 3.2" });
        await h.Ok("dtrack_find_affected", new { id = FakeDTrack.Log4Shell });
        await h.Ok("dtrack_get_analysis", new { project = "Alpha 3.1", vulnerability = FakeDTrack.Log4j44832 });
        Assert.Empty(h.DT.Writes);
    }
}
