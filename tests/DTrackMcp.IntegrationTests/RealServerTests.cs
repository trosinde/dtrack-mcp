using System.Text.Json.Nodes;

namespace DTrackMcp.IntegrationTests;

/// <summary>
/// The same end-to-end path against a real Dependency-Track 5.x, read only. Skipped unless
/// DTRACKMCP_REAL_URL and DTRACKMCP_REAL_KEY are set; DTRACKMCP_REAL_VULN (default CVE-2021-44228) names a
/// vulnerability to look up. Assertions are generic: the instance decides the exact projects and findings.
/// Write tools are never called here.
/// </summary>
public sealed class RealServerTests
{
    private static readonly string? Url = Environment.GetEnvironmentVariable("DTRACKMCP_REAL_URL");
    private static readonly string? Key = Environment.GetEnvironmentVariable("DTRACKMCP_REAL_KEY");
    private static readonly string Vuln = Environment.GetEnvironmentVariable("DTRACKMCP_REAL_VULN") is { Length: > 0 } v ? v : "CVE-2021-44228";

    private static void SkipWithoutServer() =>
        Assert.SkipWhen(string.IsNullOrEmpty(Url) || string.IsNullOrEmpty(Key),
            "No real Dependency-Track configured (DTRACKMCP_REAL_URL, DTRACKMCP_REAL_KEY).");

    private static async Task<McpProcess> StartAsync()
    {
        var mcp = new McpProcess();
        await mcp.AddConnectionAsync("REAL", new Uri(Url!), Key!, isDefault: true);
        return mcp;
    }

    [Fact]
    public async Task Connection_test_detects_the_server()
    {
        SkipWithoutServer();
        await using var mcp = await StartAsync();
        var (exit, output, error) = await mcp.RunCliAsync(["connection", "test", "REAL"]);
        Assert.True(exit == 0, error);
        Assert.Contains("REAL: Dependency-Track 5.", output);
        Assert.Contains("Projects visible:", output);
        Assert.DoesNotContain(Key!, output + error);
    }

    [Fact]
    public async Task Read_tools_end_to_end()
    {
        SkipWithoutServer();
        await using var mcp = await StartAsync();
        await mcp.StartAsync();

        var hierarchy = await mcp.CallAsync("dtrack_get_hierarchy", new JsonObject { ["depth"] = 2 });
        Assert.False(hierarchy.IsError, hierarchy.Text);

        var vuln = await mcp.CallAsync("dtrack_get_vulnerability", new JsonObject { ["id"] = Vuln });
        Assert.False(vuln.IsError, vuln.Text);

        var affected = await mcp.CallAsync("dtrack_find_affected", new JsonObject { ["id"] = Vuln });
        Assert.False(affected.IsError, affected.Text);

        if (affected.Body?["hits"]?.AsArray().FirstOrDefault() is { } hit && hit["uuid"]?.GetValue<string>() is { } leaf)
        {
            var findings = await mcp.CallAsync("dtrack_get_findings", new JsonObject { ["project"] = leaf });
            Assert.False(findings.IsError, findings.Text);

            var analysis = await mcp.CallAsync("dtrack_get_analysis", new JsonObject { ["project"] = leaf, ["vulnerability"] = Vuln });
            Assert.False(analysis.IsError, analysis.Text);

            var violations = await mcp.CallAsync("dtrack_get_policy_violations", new JsonObject { ["project"] = leaf });
            Assert.False(violations.IsError, violations.Text);
        }

        Assert.DoesNotContain(Key!, mcp.Stderr);
    }
}
