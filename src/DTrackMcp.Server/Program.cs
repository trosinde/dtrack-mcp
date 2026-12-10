using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Server;
using DTrackMcp.Core;
using DTrackMcp.Core.Audit;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.Ipc;
using DTrackMcp.Core.Permissions;
using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Tools;
using DTrackMcp.Server;

// stderr is read by MCP clients as UTF-8; stdout is owned by the MCP transport.
Console.SetError(new StreamWriter(Console.OpenStandardError(), new System.Text.UTF8Encoding(false)) { AutoFlush = true });

if (args.Contains("--version"))
{
    Console.Error.WriteLine($"{McpSetup.ServerName} {McpSetup.Version}");
    return 0;
}

var paths = AppPaths.Default();
var store = new ConnectionStore(paths, SecretProtectors.CreateDefault());

ServerSettings settings;
try
{
    settings = ServerSettings.Load(paths);
}
catch (ConfigurationException ex)
{
    Console.Error.WriteLine($"Warning: {ex.Message} – using defaults.");
    settings = new ServerSettings();
}

if (args.FirstOrDefault() == "connection")
{
    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
    return await ConnectionCommand.RunAsync(args, store, settings, Console.In, Console.Out, Console.Error, permissions: new DTrackMcp.Core.Permissions.PermissionStore(paths));
}

if (!args.Contains("--stdio"))
{
    Console.Error.WriteLine($"""
        {McpSetup.ServerName} {McpSetup.Version} – MCP server for Dependency-Track

        Usage:  dtrack-mcp --stdio
                dtrack-mcp connection …   (set up connections and API keys; see “dtrack-mcp connection”)

        The server is started by an MCP client (Claude Code, OpenCode, VS Code).
        DTrack MCP Manager manages connections, API keys and permissions.
        """);
    return 2;
}

var audit = new AuditLog(paths);
try
{
    paths.EnsureCreated();
    audit.Cleanup();
    new DTrackMcp.Core.Writes.JobStore(paths).Cleanup();
    if (store.GetAll().Count == 0)
    {
        Console.Error.WriteLine("Note: no Dependency-Track connection configured – open DTrack MCP Manager.");
    }
}
catch (Exception ex) when (ex is ConfigurationException or IOException or UnauthorizedAccessException)
{
    // Keep stdout clean; the problem is reported again as a tool error on the first call.
    Console.Error.WriteLine($"Warning: {ex.Message}");
}

await using var manager = new ManagerChannel(new NamedPipeClientTransport(PipeNames.ForCurrentUser()), version: McpSetup.Version);
manager.Start();

var sessions = new DTrackSessionFactory(store, settings);
var executor = new ToolExecutor(store, sessions, audit, new PermissionStore(paths), manager);
var options = McpSetup.CreateOptions(executor);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var transport = new StdioServerTransport(McpSetup.ServerName, NullLoggerFactory.Instance);
await using var server = McpServer.Create(transport, options, NullLoggerFactory.Instance);
using var monitor = ToolListMonitor.ForServer(executor, paths, server);
manager.ReloadRequested += monitor.Trigger;
manager.ReloadRequested += sessions.ClearCaches;
// Before an update the Manager asks running servers to exit so dtrack-mcp.exe can be replaced.
manager.ExitRequested += () =>
{
    Console.Error.WriteLine("DTrack MCP Manager is installing an update – server is exiting.");
    cts.Cancel();
};

// Detect the version of every connection at start (in the background); a change updates
// connections.json and with it the tool list (notifications/tools/list_changed).
_ = Task.Run(async () =>
{
    try
    {
        foreach (var connection in store.GetAll().Where(store.HasApiKey))
        {
            try
            {
                await sessions.GetAsync(connection, store.GetApiKey(connection), cts.Token);
            }
            catch (Exception ex) when (ex is DTrackApiException or SecretUnreadableException)
            {
                Console.Error.WriteLine($"Connection {connection.Name}: {SecretScrubber.Scrub(ex.Message, null)}");
            }
        }
    }
    catch (Exception ex) when (ex is ConfigurationException or OperationCanceledException or IOException)
    {
    }
});

try
{
    await server.RunAsync(cts.Token);
}
catch (OperationCanceledException)
{
}

return 0;
