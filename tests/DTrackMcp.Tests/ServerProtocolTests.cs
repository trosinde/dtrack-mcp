using System.IO.Pipelines;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Server;
using DTrackMcp.Server;

namespace DTrackMcp.Tests;

/// <summary>Talks raw JSON-RPC to the server over in-memory streams, like a client over stdio.</summary>
public sealed class ServerProtocolTests : IAsyncDisposable
{
    private readonly Harness _h = new();
    private readonly Pipe _toServer = new();
    private readonly Pipe _fromServer = new();
    private readonly CancellationTokenSource _cts = new(TimeSpan.FromSeconds(30));
    private readonly McpServer _server;
    private readonly Task _run;
    private readonly StreamReader _reader;
    private int _id;

    public ServerProtocolTests()
    {
        var transport = new StreamServerTransport(_toServer.Reader.AsStream(), _fromServer.Writer.AsStream(), McpSetup.ServerName, NullLoggerFactory.Instance);
        _server = McpServer.Create(transport, McpSetup.CreateOptions(_h.Executor), NullLoggerFactory.Instance);
        _run = _server.RunAsync(_cts.Token);
        _reader = new StreamReader(_fromServer.Reader.AsStream(), Encoding.UTF8);
    }

    private async Task Send(JsonObject message)
    {
        var bytes = Encoding.UTF8.GetBytes(message.ToJsonString() + "\n");
        await _toServer.Writer.WriteAsync(bytes, _cts.Token);
    }

    private async Task<JsonNode> Request(string method, JsonObject? @params = null)
    {
        var id = ++_id;
        await Send(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = @params ?? new JsonObject() });
        while (true)
        {
            var line = await _reader.ReadLineAsync(_cts.Token) ?? throw new EndOfStreamException();
            var msg = JsonNode.Parse(line)!; // every stdout line must be JSON-RPC
            Assert.Equal("2.0", msg["jsonrpc"]!.GetValue<string>());
            if (msg["id"]?.GetValue<int>() == id)
            {
                return msg;
            }
        }
    }

    private async Task Initialize()
    {
        var init = await Request("initialize", new JsonObject
        {
            ["protocolVersion"] = "2025-06-18",
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = "claude-code", ["version"] = "1.0" },
        });
        Assert.Equal("dtrack-mcp", init["result"]!["serverInfo"]!["name"]!.GetValue<string>());
        Assert.True(init["result"]!["capabilities"]!["tools"]!["listChanged"]!.GetValue<bool>());
        Assert.Contains("dtrack_find_affected", init["result"]!["instructions"]!.GetValue<string>());
        await Send(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" });
    }

    [Fact]
    public async Task Reload_notifies_only_when_the_tool_list_changed()
    {
        var sent = 0;
        using var monitor = new ToolListMonitor(_h.Executor, _h.Paths, _ =>
        {
            Interlocked.Increment(ref sent);
            return Task.CompletedTask;
        });

        Assert.False(await monitor.CheckAsync(_cts.Token));
        Assert.Equal(0, sent);

        _h.SetMode(FakeDTrack.Alpha, Core.ToolGroup.TriageWrite, Core.Permissions.PermissionMode.Allowed);
        monitor.Trigger(); // what "reload" from the Manager calls
        await Eventually.True(() => Volatile.Read(ref sent) == 1);
        Assert.False(await monitor.CheckAsync(_cts.Token));
    }

    [Fact]
    public async Task Initialize_and_list_tools()
    {
        await Initialize();
        var tools = (await Request("tools/list"))["result"]!["tools"]!.AsArray();
        Assert.Equal(
            ["dtrack_list_connections", "ping", "dtrack_get_vulnerability", "dtrack_find_affected", "dtrack_find_component", "dtrack_get_hierarchy",
             "dtrack_get_project_versions", "dtrack_get_findings", "dtrack_diff_findings", "dtrack_get_policy_violations", "dtrack_get_analysis", "dtrack_find_related_analyses"],
            tools.Select(t => t!["name"]!.GetValue<string>()));
        Assert.All(tools, t => Assert.True(t!["annotations"]!["readOnlyHint"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Call_tool_uses_client_name_from_initialize()
    {
        await Initialize();
        var call = await Request("tools/call", new JsonObject { ["name"] = "dtrack_get_findings", ["arguments"] = new JsonObject { ["project"] = "Alpha 3.2" } });
        Assert.NotEqual(true, call["result"]!["isError"]?.GetValue<bool>());
        Assert.StartsWith("Atlas / Alpha / Alpha 3.2:", call["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.Equal("Claude Code", _h.Records().Single().Client);
    }

    [Fact]
    public async Task Tool_errors_are_results_not_protocol_errors()
    {
        await Initialize();
        var call = await Request("tools/call", new JsonObject { ["name"] = "dtrack_get_hierarchy", ["arguments"] = new JsonObject { ["connection"] = "NOPE" } });
        Assert.Null(call["error"]);
        Assert.True(call["result"]!["isError"]!.GetValue<bool>());
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        _toServer.Writer.Complete();
        try
        {
            await _run;
        }
        catch (OperationCanceledException)
        {
        }

        await _server.DisposeAsync();
        _h.Dispose();
        _cts.Dispose();
    }
}
