namespace DTrackMcp.Core.Writes;

/// <summary>
/// The comment added to every assessment change (switchable per connection). The API key is shared, so
/// Dependency-Track cannot tell who changed what; this line names the Windows user, the client and the time.
/// </summary>
public static class Attribution
{
    /// <summary>"Set by mmuster via Claude Code (DTrack MCP) · 2026-12-10 09:14".</summary>
    public static string Line(string user, string client, DateTimeOffset time) =>
        $"Set by {user} via {client} (DTrack MCP) · {time:yyyy-MM-dd HH:mm}";
}
