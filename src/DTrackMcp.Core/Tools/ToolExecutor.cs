using System.Diagnostics;
using System.Text.Json;
using DTrackMcp.Core.Audit;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Ipc;
using DTrackMcp.Core.Permissions;
using DTrackMcp.Core.Writes;

namespace DTrackMcp.Core.Tools;

public sealed record ToolCallResult(string Text, bool IsError);

/// <summary>
/// Resolves the connection, applies permissions (block / approval / pause) per project, runs one
/// tool, maps errors to actionable messages and writes the audit record.
/// </summary>
public sealed class ToolExecutor
{
    public const string PausedText = "Paused by the user";
    public const string DeniedText = "Denied by the user";
    public const string TimedOutText = "No answer – denied";
    public const string NoManagerText = "DTrack MCP Manager not running – approval not possible";

    private readonly ConnectionStore _store;
    private readonly IDTrackSessionFactory _sessions;
    private readonly AuditLog _audit;
    private readonly PermissionStore _permissions;
    private readonly IManagerChannel _manager;
    private readonly TimeProvider _time;
    private readonly Writes.PreviewStore _previews;
    private readonly Writes.JobStore _jobs;

    public ToolExecutor(ConnectionStore store, IDTrackSessionFactory sessions, AuditLog audit,
        PermissionStore? permissions = null, IManagerChannel? manager = null, TimeProvider? time = null)
    {
        _store = store;
        _sessions = sessions;
        _audit = audit;
        _permissions = permissions ?? new PermissionStore(store.Paths);
        _manager = manager ?? new NoManagerChannel();
        _time = time ?? TimeProvider.System;
        _previews = new Writes.PreviewStore(_time);
        _jobs = new Writes.JobStore(store.Paths, _time);
    }

    public PermissionStore Permissions => _permissions;

    /// <summary>Previews of this server process (dry runs of the write tools).</summary>
    public Writes.PreviewStore Previews => _previews;

    public Writes.JobStore Jobs => _jobs;

    public string Instructions()
    {
        try
        {
            return ServerInstructions.Build(_store.GetAll());
        }
        catch (ConfigurationException)
        {
            return ServerInstructions.Build([]);
        }
    }

    public IReadOnlyList<ToolDefinition> VisibleTools()
    {
        try
        {
            return ToolListing.Visible(_permissions.Get(), _store.GetAll());
        }
        catch (ConfigurationException)
        {
            return ToolCatalog.All;
        }
    }

    public async Task<ToolCallResult> ExecuteAsync(string toolName, IReadOnlyDictionary<string, JsonElement>? arguments, string clientName, CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        var tool = ToolCatalog.Find(toolName);
        var args = new ToolArgs(arguments);
        Connection? connection = null;
        string? apiKey = null;
        string? requestId = null;
        ToolInvocation? invocation = null;
        DTrackSession? session = null;

        _manager.SetClientName(clientName);
        _manager.NotifyCall();

        ToolCallResult Finish(string text, bool isError, AuditOutcome outcome, string result)
        {
            text = SecretScrubber.Scrub(text, apiKey);
            TryAudit(new AuditRecord
            {
                Time = _time.GetUtcNow(),
                Client = clientName,
                Tool = toolName,
                Connection = connection?.Name,
                Project = ProjectText(invocation?.Projects),
                DurationMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                Outcome = outcome,
                Result = result,
                IsWrite = tool?.IsWrite ?? false,
                Findings = invocation?.FindingCount,
                RequestId = requestId,
                ProcessId = Environment.ProcessId,
                Step = invocation?.WriteStep,
                PreviewId = invocation?.PreviewId,
                JobId = invocation?.JobId,
                Done = invocation?.WriteCounts?.Done,
                Skipped = invocation?.WriteCounts?.Skipped,
                Failed = invocation?.WriteCounts?.Failed,
            });
            return new ToolCallResult(text, isError);
        }

        if (tool is null)
        {
            return Finish($"Unknown tool “{toolName}”.", true, AuditOutcome.Error, "unknown tool");
        }

        if (_manager.IsPaused)
        {
            return Finish(PausedText + " – resume in DTrack MCP Manager.", true, AuditOutcome.Blocked, "paused");
        }

        try
        {
            PermissionSettings settings;
            try
            {
                settings = _permissions.Get();
            }
            catch (ConfigurationException ex)
            {
                // Fail closed: an unreadable permission file never grants rights.
                return Finish($"Permissions not readable – open DTrack MCP Manager. {ex.Message}", true, AuditOutcome.Blocked, "blocked");
            }

            if (tool.NeedsConnection)
            {
                // Executing a preview: its connection, unless "connection" names one.
                var connectionName = args.String("connection")
                    ?? (tool.IsWrite && args.String("previewId") is { } pid ? _previews.Peek(pid)?.ConnectionName : null);
                connection = Resolve(connectionName, out var error);
                if (connection is null)
                {
                    return Finish(error!, true, AuditOutcome.Error, "no connection");
                }

                if (ToolListing.BlockedEverywhere(tool, connection, settings))
                {
                    var reason = PermissionEvaluator.Evaluate(tool, connection, null, settings).Reason + "."
                        + (tool.IsWrite ? " Writing is off until the user sets “Triage write” to Ask (or Allowed) on a product under “Tools & permissions” in DTrack MCP Manager." : "");
                    return Finish(reason, true, AuditOutcome.Blocked, "blocked");
                }

                apiKey = _store.GetApiKey(connection);
                session = await _sessions.GetAsync(connection, apiKey, ct).ConfigureAwait(false);
            }
            else if (PermissionEvaluator.Evaluate(tool, null, null, settings).Mode == PermissionMode.Blocked)
            {
                return Finish("Tool blocked.", true, AuditOutcome.Blocked, "blocked");
            }

            invocation = new ToolInvocation
            {
                Args = args,
                Session = session,
                Store = _store,
                Time = _time,
                Permissions = settings,
                CancellationToken = ct,
                Authorize = projects => AuthorizeAsync(tool, connection!, projects, settings, clientName, started, id => requestId = id, null, true, ct),
                AuthorizeWrite = (projects, write) => AuthorizeAsync(tool, connection!, projects, settings, clientName, started, id => requestId = id, write, write is not null, ct),
                AuthorizeRead = (other, projects) => AuthorizeAsync(other, connection!, projects, settings, clientName, started, id => requestId = id, null, true, ct),
                AuthorizeConnection = () => AuthorizeConnectionAsync(tool, connection!, settings, clientName, started, id => requestId = id, ct),
                Client = clientName,
                Previews = _previews,
                Jobs = _jobs,
            };

            var text = await tool.Handler(invocation).ConfigureAwait(false);
            MarkAuth(connection, failed: false);
            return Finish(text, false, AuditOutcome.Ok, "OK");
        }
        catch (ToolRefusedException ex)
        {
            return Finish(ex.Message, true, ex.Outcome, ex.AuditResult);
        }
        catch (DTrackApiException ex)
        {
            if (ex.Kind == DTrackErrorKind.Unauthorized)
            {
                MarkAuth(connection, failed: true);
            }

            return Finish(ex.Message, true, AuditOutcome.Error, ex.ShortResult);
        }
        catch (ToolArgumentException ex)
        {
            return Finish(ex.Message, true, AuditOutcome.Error, "invalid parameters");
        }
        catch (SecretUnreadableException ex)
        {
            return Finish(ex.Message, true, AuditOutcome.Error, SecretUnreadableException.ShortText);
        }
        catch (ConfigurationException ex)
        {
            return Finish($"Configuration invalid – open DTrack MCP Manager. {ex.Message}", true, AuditOutcome.Error, "configuration invalid");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Finish("Canceled.", true, AuditOutcome.Error, "canceled");
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException or FormatException or UnauthorizedAccessException or KeyNotFoundException)
        {
            return Finish($"Internal error ({ex.GetType().Name}): {ex.Message}", true, AuditOutcome.Error, "internal error");
        }
    }

    /// <summary>
    /// Applies the effective mode per project: Blocked projects drop out (named in the answer),
    /// Ask projects need one approval for the whole call.
    /// </summary>
    private async Task<ProjectAuthorization> AuthorizeAsync(ToolDefinition tool, Connection connection, IReadOnlyList<ProjectScope> projects,
        PermissionSettings settings, string clientName, long started, Action<string> setRequestId, WriteApproval? write, bool mayAsk, CancellationToken ct)
    {
        var allowed = new List<ProjectScope>();
        var ask = new List<ProjectScope>();
        var refused = new List<(ProjectScope, string)>();
        foreach (var p in projects)
        {
            var d = PermissionEvaluator.Evaluate(tool, connection, p, settings);
            switch (d.Mode)
            {
                case PermissionMode.Blocked:
                    refused.Add((p, d.Reason ?? "Tool blocked"));
                    break;
                case PermissionMode.Ask when mayAsk:
                    ask.Add(p);
                    break;
                default:
                    allowed.Add(p);
                    break;
            }
        }

        if (ask.Count > 0)
        {
            var now = _time.GetUtcNow();
            var request = new ApprovalRequest
            {
                Client = clientName,
                Tool = tool.Name,
                Connection = connection.Name,
                Projects = ask.Select(a => a.Path).ToList(),
                Chain = ask.Count == 1 && ask[0].Chain.Count > 0 ? ask[0].Chain : null,
                Title = write is null ? $"{clientName} wants to run {tool.Name} in {ProjectText(Paths(ask))}" : $"{clientName} wants to {write.Phrase}",
                Summary = write is null
                    ? $"{tool.Name} on {connection.Name}: {ask.Count} project(s) – {ProjectText(Paths(ask), 10)}"
                    : $"{tool.Name} on {connection.Name}: {write.Phrase}",
                FindingCount = write?.Count,
                Write = write,
                CreatedAt = now,
                ExpiresAt = now + _manager.ApprovalTimeout,
                ProcessId = Environment.ProcessId,
            };
            setRequestId(request.RequestId);
            TryAudit(new AuditRecord
            {
                Time = now,
                Client = clientName,
                Tool = tool.Name,
                Connection = connection.Name,
                Project = ProjectText(Paths(ask)),
                DurationMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                Outcome = AuditOutcome.Pending,
                Result = "waiting for approval",
                IsWrite = tool.IsWrite,
                Findings = write?.Count,
                RequestId = request.RequestId,
                ProcessId = Environment.ProcessId,
                Step = write is null ? null : Writes.WriteStep.Execute,
                PreviewId = write?.PreviewId,
            });

            var outcome = await _manager.RequestApprovalAsync(request, ct).ConfigureAwait(false);
            switch (outcome)
            {
                case ApprovalOutcome.Approved:
                    allowed.AddRange(ask);
                    break;
                case ApprovalOutcome.Denied:
                    throw new ToolRefusedException(DeniedText + ".", "denied", AuditOutcome.Denied);
                case ApprovalOutcome.TimedOut:
                    throw new ToolRefusedException($"{TimedOutText} (after {_manager.ApprovalTimeout.TotalMinutes:0.#} min).", "denied", AuditOutcome.Denied);
                default:
                    throw new ToolRefusedException(NoManagerText + ". Start the Manager or set the tool to “Allowed” under “Tools & permissions”.", "denied – Manager not running", AuditOutcome.Denied);
            }
        }

        return new ProjectAuthorization(allowed, refused);
    }

    private static IReadOnlyList<string> Paths(IEnumerable<ProjectScope> scopes) => scopes.Select(s => s.Path).ToList();

    /// <summary>Connection-level mode for tools that touch no project: Blocked refuses, Ask asks once.</summary>
    private async Task AuthorizeConnectionAsync(ToolDefinition tool, Connection connection, PermissionSettings settings, string clientName, long started, Action<string> setRequestId, CancellationToken ct)
    {
        var d = PermissionEvaluator.Evaluate(tool, connection, null, settings);
        if (d.Mode == PermissionMode.Blocked)
        {
            throw new ToolRefusedException((d.Reason ?? "Tool blocked") + ".", "blocked", AuditOutcome.Blocked);
        }

        if (d.Mode == PermissionMode.Ask)
        {
            var scope = new ProjectScope("", $"connection {connection.Name}", []);
            await AuthorizeAsync(tool, connection, [scope], settings, clientName, started, setRequestId, null, true, ct).ConfigureAwait(false);
        }
    }

    public Connection? Resolve(string? name, out string? error)
    {
        var all = _store.GetAll();
        if (all.Count == 0)
        {
            error = "No Dependency-Track connection configured – add one in DTrack MCP Manager (or: dtrack-mcp connection add NAME URL).";
            return null;
        }

        var found = _store.Find(name);
        if (found is not null)
        {
            error = null;
            return found;
        }

        var names = string.Join(", ", all.Select(i => i.Name));
        error = string.IsNullOrWhiteSpace(name)
            ? $"No default connection set. Give “connection”: {names}."
            : $"Unknown connection “{name}”. Configured: {names}.";
        return null;
    }

    internal static string? ProjectText(IReadOnlyList<string>? projects, int max = 5)
    {
        if (projects is null || projects.Count == 0)
        {
            return null;
        }

        return projects.Count <= max ? string.Join(", ", projects) : string.Join(", ", projects.Take(max)) + $" +{projects.Count - max}";
    }

    private void MarkAuth(Connection? connection, bool failed)
    {
        if (connection is null || (connection.LastAuthFailure is not null) == failed)
        {
            return;
        }

        try
        {
            _store.Update(connection.Id, i => i.LastAuthFailure = failed ? _time.GetUtcNow() : null);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or ConfigurationException)
        {
            // Status is informational; never fail a call because of it.
        }
    }

    private void TryAudit(AuditRecord record)
    {
        try
        {
            _audit.Append(record);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Log not writable: {ex.Message}");
        }
    }
}

public static class ClientNames
{
    /// <summary>Maps MCP clientInfo names to the names shown in the Manager.</summary>
    public static string Display(string? clientInfoName)
    {
        if (string.IsNullOrWhiteSpace(clientInfoName))
        {
            return "unknown";
        }

        var n = clientInfoName.Trim().ToLowerInvariant();
        return n switch
        {
            _ when n.Contains("claude-code") || n == "claude code" => "Claude Code",
            _ when n.Contains("claude") => "Claude Desktop",
            _ when n.Contains("opencode") => "OpenCode",
            _ when n.Contains("visual studio code") || n.Contains("vscode") || n.Contains("copilot") => "VS Code / Copilot",
            _ => clientInfoName.Trim(),
        };
    }
}
