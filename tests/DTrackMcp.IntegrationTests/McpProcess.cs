using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace DTrackMcp.IntegrationTests;

/// <summary>Result of a tools/call: the text Claude Code would see.</summary>
public sealed record ToolResult(bool IsError, string Text)
{
    /// <summary>The first line: the summary the server puts in front of the JSON.</summary>
    public string Summary => Text.Split('\n')[0];

    public JsonNode? Body => Text.IndexOf('\n') is var i and > 0 ? JsonNode.Parse(Text[(i + 1)..]) : null;
}

/// <summary>
/// The real dtrack-mcp process with its own data root. Runs the connection CLI and speaks JSON-RPC over
/// stdio like Claude Code does. Every stdout line must be JSON-RPC; diagnostics belong to stderr.
/// </summary>
public sealed class McpProcess : IAsyncDisposable
{
    private readonly Dictionary<string, string> _env = [];
    private Process? _server;
    private int _id;
    private readonly StringBuilder _stderr = new();

    public McpProcess()
    {
        DataRoot = Directory.CreateTempSubdirectory("dtrackmcp-it-").FullName;
        _env["DTRACKMCP_DATA"] = DataRoot;
        // A pipe nobody listens on: tools that need an approval report that the Manager is not running.
        _env["DTRACKMCP_PIPE"] = "DTrackMcp-it-" + Guid.NewGuid().ToString("N");
    }

    public string DataRoot { get; }

    public string Stderr
    {
        get
        {
            lock (_stderr)
            {
                return _stderr.ToString();
            }
        }
    }

    public void SetEnvironment(string name, string value) => _env[name] = value;

    /// <summary>config.json in the data root (e.g. a short timeout).</summary>
    public void WriteSettings(JsonObject settings) => File.WriteAllText(Path.Combine(DataRoot, "config.json"), settings.ToJsonString());

    /// <summary>Registers a connection through the CLI. The API key goes to stdin (stored with DPAPI on Windows) and to DTRACKMCP_KEY_&lt;NAME&gt; (elsewhere).</summary>
    public async Task AddConnectionAsync(string name, Uri url, string apiKey, bool isDefault = false)
    {
        _env["DTRACKMCP_KEY_" + name.ToUpperInvariant()] = apiKey;
        string[] args = ["connection", "add", name, url.ToString().TrimEnd('/'), "--allow-http", .. isDefault ? new[] { "--default" } : []];
        var (exit, output, error) = await RunCliAsync(args, apiKey + "\n");
        Assert.True(exit == 0, $"connection add failed ({exit}): {output} {error}");
    }

    /// <summary>dtrack-mcp connection test: detects the version and the key's rights and applies the product tree.</summary>
    public async Task TestConnectionAsync(string name)
    {
        var (exit, output, error) = await RunCliAsync(["connection", "test", name]);
        Assert.True(exit == 0, $"connection test failed ({exit}): {output} {error}");
    }

    /// <summary>dtrack-mcp connection write: sets “Triage write” on a node or leaf (path or UUID).</summary>
    public async Task SetTriageWriteAsync(string name, string project, string mode)
    {
        var (exit, output, error) = await RunCliAsync(["connection", "write", name, project, mode]);
        Assert.True(exit == 0, $"connection write failed ({exit}): {output} {error}");
    }

    /// <summary>Waits until stderr contains <paramref name="text"/> (diagnostics arrive asynchronously).</summary>
    public async Task<bool> WaitForStderrAsync(string text, TimeSpan? timeout = null)
    {
        var until = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (DateTime.UtcNow < until)
        {
            if (Stderr.Contains(text, StringComparison.Ordinal))
            {
                return true;
            }

            await Task.Delay(50);
        }

        return Stderr.Contains(text, StringComparison.Ordinal);
    }

    public async Task<(int Exit, string Output, string Error)> RunCliAsync(string[] args, string stdin = "")
    {
        using var p = Process.Start(StartInfo(args))!;
        await p.StandardInput.WriteAsync(stdin);
        p.StandardInput.Close();
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await p.WaitForExitAsync(cts.Token);
        return (p.ExitCode, await output, await error);
    }

    /// <summary>Starts dtrack-mcp --stdio and initializes the MCP session as Claude Code.</summary>
    public async Task<JsonNode> StartAsync()
    {
        _server = Process.Start(StartInfo(["--stdio"]))!;
        _server.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (_stderr)
                {
                    _stderr.AppendLine(e.Data);
                }
            }
        };
        _server.BeginErrorReadLine();
        var init = await RequestAsync("initialize", new JsonObject
        {
            ["protocolVersion"] = "2025-06-18",
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = "claude-code", ["version"] = "2.0.0" },
        });
        await SendAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" });
        return init["result"]!;
    }

    public async Task<IReadOnlyList<string>> ListToolsAsync()
    {
        var result = await RequestAsync("tools/list", new JsonObject());
        return result["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToList();
    }

    public async Task<ToolResult> CallAsync(string tool, JsonObject? arguments = null)
    {
        var msg = await RequestAsync("tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments ?? new JsonObject() });
        Assert.True(msg["error"] is null, $"{tool}: JSON-RPC error {msg["error"]}");
        var result = msg["result"]!;
        var text = string.Concat(result["content"]!.AsArray().Select(c => c!["text"]?.GetValue<string>()));
        return new ToolResult(result["isError"]?.GetValue<bool>() ?? false, text);
    }

    /// <summary>Reads stdout until the server sends the notification <paramref name="method"/>; fails after the timeout.</summary>
    public async Task WaitForNotificationAsync(string method, TimeSpan? timeout = null)
    {
        using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(20));
        try
        {
            while (true)
            {
                var line = await _server!.StandardOutput.ReadLineAsync(cts.Token)
                    ?? throw new EndOfStreamException($"dtrack-mcp ended. stderr:\n{Stderr}");
                if (JsonNode.Parse(line)?["method"]?.GetValue<string>() == method)
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            Assert.Fail($"No {method} from dtrack-mcp in time. stderr:\n{Stderr}");
        }
    }

    private async Task SendAsync(JsonObject message)
    {
        await _server!.StandardInput.WriteLineAsync(message.ToJsonString());
        await _server.StandardInput.FlushAsync();
    }

    private async Task<JsonNode> RequestAsync(string method, JsonObject @params)
    {
        var id = ++_id;
        await SendAsync(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = @params });
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        while (true)
        {
            var line = await _server!.StandardOutput.ReadLineAsync(cts.Token)
                ?? throw new EndOfStreamException($"dtrack-mcp ended. stderr:\n{Stderr}");
            JsonNode msg;
            try
            {
                msg = JsonNode.Parse(line)!;
            }
            catch (System.Text.Json.JsonException)
            {
                throw new Xunit.Sdk.XunitException($"Non-JSON line on stdout (stdout belongs to MCP): {line}");
            }

            Assert.Equal("2.0", msg["jsonrpc"]?.GetValue<string>());
            if (msg["id"] is JsonValue v && v.TryGetValue<int>(out var got) && got == id)
            {
                return msg;
            }
        }
    }

    private ProcessStartInfo StartInfo(IEnumerable<string> args)
    {
        var (file, prefix) = ServerCommand();
        var psi = new ProcessStartInfo(file)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardInputEncoding = new UTF8Encoding(false),
        };
        foreach (var a in prefix.Concat(args))
        {
            psi.ArgumentList.Add(a);
        }

        foreach (var (k, v) in _env)
        {
            psi.Environment[k] = v;
        }

        return psi;
    }

    /// <summary>DTRACKMCP_EXE (e.g. the published dtrack-mcp.exe) or the server's build output next to this test's output.</summary>
    internal static (string File, string[] Prefix) ServerCommand()
    {
        if (Environment.GetEnvironmentVariable("DTRACKMCP_EXE") is { Length: > 0 } exe)
        {
            return exe.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? ("dotnet", [exe]) : (exe, []);
        }

        // tests/DTrackMcp.IntegrationTests/bin/<Configuration>/net10.0/ → src/DTrackMcp.Server/bin/<Configuration>/net10.0/
        var here = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var tfm = here.Name;
        var configuration = here.Parent!.Name;
        var repo = here.Parent.Parent!.Parent!.Parent!.Parent!.FullName;
        var dll = Path.Combine(repo, "src", "DTrackMcp.Server", "bin", configuration, tfm, "dtrack-mcp.dll");
        if (!File.Exists(dll))
        {
            throw new FileNotFoundException("dtrack-mcp.dll not found – build DTrackMcp.sln first or set DTRACKMCP_EXE.", dll);
        }

        return ("dotnet", [dll]);
    }

    public async ValueTask DisposeAsync()
    {
        if (_server is not null)
        {
            try
            {
                _server.StandardInput.Close();
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await _server.WaitForExitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                _server.Kill(entireProcessTree: true);
            }

            _server.Dispose();
        }

        try
        {
            Directory.Delete(DataRoot, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
