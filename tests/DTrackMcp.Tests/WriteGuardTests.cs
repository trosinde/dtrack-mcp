namespace DTrackMcp.Tests;

/// <summary>
/// The only write is the analysis of a finding: PUT /api/v1/analysis in DTrack/DTrackWriter.cs, used only by
/// dtrack_set_analysis and dtrack_copy_analysis (Tools/TriageWriteTools.cs, through Writes/WriteEngine.cs).
/// No other source may call a writing HTTP verb, and no file may name another writing endpoint.
/// </summary>
public sealed class WriteGuardTests
{
    internal const string WriterFile = "DTrackWriter.cs";

    /// <summary>Files allowed to reference <c>IDTrackWriter</c> / <c>SetAnalysisAsync</c>.</summary>
    private static readonly string[] WriterUsers = ["DTrackWriter.cs", "WriteEngine.cs", "TriageWriteTools.cs", "DTrackSession.cs", "ToolDefinition.cs"];

    private static readonly string[] WritingWords =
        ["PostAsync", "PutAsync", "DeleteAsync", "PatchAsync", "HttpMethod.Post", "HttpMethod.Put", "HttpMethod.Delete", "HttpMethod.Patch"];

    /// <summary>Writing endpoints of Dependency-Track the server must never call (BOM upload, VEX, projects, policies …).</summary>
    private static readonly string[] NeverAllowed =
        ["api/v1/bom", "api/v1/vex", "api/v1/violation/analysis", "api/v1/policy", "api/v1/team", "api/v1/user/", "api/v1/acl", "api/v1/tag", "api/v1/project/batchDelete"];

    private static readonly string[] Exempt = ["api/v1/team/self", "api/v1/user/self/permissions"];

    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DTrackMcp.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("DTrackMcp.sln not found above the test output.");
    }

    /// <summary>Violations in the given source files as "file: word".</summary>
    internal static IReadOnlyList<string> Violations(IEnumerable<string> files)
    {
        var hits = new List<string>();
        foreach (var f in files)
        {
            var text = File.ReadAllText(f);
            foreach (var e in Exempt)
            {
                text = text.Replace(e, "", StringComparison.Ordinal);
            }

            var name = Path.GetFileName(f);
            hits.AddRange(NeverAllowed.Where(w => text.Contains(w, StringComparison.Ordinal)).Select(w => $"{name}: {w}"));
            if (name != WriterFile)
            {
                hits.AddRange(WritingWords.Where(w => text.Contains(w, StringComparison.Ordinal)).Select(w => $"{name}: {w}"));
            }

            if (!WriterUsers.Contains(name) && (text.Contains("SetAnalysisAsync", StringComparison.Ordinal) || text.Contains("IDTrackWriter", StringComparison.Ordinal)))
            {
                hits.Add($"{name}: uses the writer");
            }
        }

        return hits;
    }

    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    [Fact]
    public void Only_DTrackWriter_sends_writing_requests()
    {
        Assert.Empty(Violations(SourceFiles()));
    }

    [Fact]
    public void DTrackWriter_exists_once_in_Core_and_puts_only_the_analysis()
    {
        var writers = SourceFiles().Where(f => Path.GetFileName(f) == WriterFile).ToList();
        var single = Assert.Single(writers);
        Assert.Contains($"DTrackMcp.Core{Path.DirectorySeparatorChar}DTrack{Path.DirectorySeparatorChar}", single, StringComparison.Ordinal);
        var text = File.ReadAllText(single);
        Assert.Contains("\"api/v1/analysis\"", text);
        Assert.DoesNotContain("HttpMethod.Post", text);
        Assert.DoesNotContain("HttpMethod.Delete", text);
    }

    [Fact]
    public void Guard_finds_a_planted_put_and_forbidden_endpoints()
    {
        using var dir = new TempDir();
        var planted = Path.Combine(dir.Path, "FindingTools.cs");
        File.WriteAllText(planted, "await http.PutAsync(\"api/v1/analysis\", content); await writer.SetAnalysisAsync(u, ct);");
        var writer = Path.Combine(dir.Path, WriterFile);
        File.WriteAllText(writer, "Send(HttpMethod.Put, \"api/v1/analysis\"); Send(HttpMethod.Put, \"api/v1/bom\");");

        var hits = Violations([planted, writer]);

        Assert.Contains("FindingTools.cs: PutAsync", hits);
        Assert.Contains("FindingTools.cs: uses the writer", hits);
        Assert.Contains("DTrackWriter.cs: api/v1/bom", hits);
        Assert.DoesNotContain("DTrackWriter.cs: HttpMethod.Put", hits);
    }
}
