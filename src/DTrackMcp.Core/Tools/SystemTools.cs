using System.Text.Json.Nodes;
using DTrackMcp.Core.Connections;

namespace DTrackMcp.Core.Tools;

internal static class SystemTools
{
    public static readonly ToolDefinition Ping = new(
        "ping",
        ToolGroup.System,
        "Checks that the DTrack MCP server runs. Does not contact Dependency-Track.",
        Schema.Create().Build(),
        inv => Task.FromResult(Output.Format("pong", new JsonObject
        {
            ["server"] = "dtrack-mcp",
            ["time"] = Output.Date(inv.Time.GetUtcNow()),
            ["connections"] = SafeCount(inv.Store),
        })),
        NeedsConnection: false);

    public static readonly ToolDefinition ListConnections = new(
        "dtrack_list_connections",
        ToolGroup.System,
        "Lists the configured Dependency-Track connections with version, API key status, the key's permissions and hidden projects. Use the names as “connection” in the other tools.",
        Schema.Create().Build(),
        inv =>
        {
            var all = inv.Store.GetAll();
            var now = inv.Time.GetUtcNow();
            var list = Output.Array(all.Select(i =>
            {
                var caps = i.Detected?.Capabilities;
                return (JsonNode)new JsonObject
                {
                    ["name"] = i.Name,
                    ["url"] = i.Url,
                    ["default"] = i.IsDefault || all.Count == 1 ? true : null,
                    ["version"] = caps?.Version,
                    ["supported"] = caps is { IsSupported: false } ? false : null,
                    ["apiKey"] = KeyStatus(inv.Store, i, now),
                    ["permissions"] = i.Rights is null ? null : Output.Strings(i.Rights.Permissions.Where(p => DtPermissions.Shown.Contains(p) || p == DtPermissions.VulnerabilityAnalysis)),
                    ["hiddenProjects"] = i.HiddenProjects.Count == 0 ? null : i.HiddenProjects.Count,
                };
            }));
            var summary = all.Count == 0
                ? "No Dependency-Track connection configured – add one in DTrack MCP Manager (or: dtrack-mcp connection add NAME URL)."
                : Output.Count(all.Count, "connection") + ": " + string.Join(", ", all.Select(i => i.Name));
            return Task.FromResult(Output.Format(summary, new JsonObject { ["connections"] = list }));
        },
        NeedsConnection: false);

    internal static string KeyStatus(ConnectionStore store, Connection i, DateTimeOffset now)
    {
        if (!store.HasApiKey(i))
        {
            return "missing";
        }

        if (i.LastAuthFailure is not null)
        {
            return "rejected (401)";
        }

        if (i.KeyExpiresAt is { } exp)
        {
            if (exp <= now)
            {
                return "expired";
            }

            if (exp - now < TimeSpan.FromDays(7))
            {
                return $"expires {Output.Date(exp)}";
            }
        }

        return "ok";
    }

    private static int? SafeCount(ConnectionStore store)
    {
        try
        {
            return store.GetAll().Count;
        }
        catch (ConfigurationException)
        {
            return null;
        }
    }
}
