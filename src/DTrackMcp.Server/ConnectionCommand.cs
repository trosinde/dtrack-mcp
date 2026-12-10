using DTrackMcp.Core;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.Permissions;
using DTrackMcp.Core.DTrack;

namespace DTrackMcp.Server;

/// <summary>
/// dtrack-mcp connection … – sets up connections and API keys without the Manager. The key is read from
/// stdin and stored with DPAPI; it is never printed.
/// </summary>
internal static class ConnectionCommand
{
    public const string Usage = """
        Usage:  dtrack-mcp connection list
                dtrack-mcp connection add <name> <url> [--default] [--allow-http] [--expires yyyy-mm-dd]
                dtrack-mcp connection set-key <name>
                dtrack-mcp connection test <name>
                dtrack-mcp connection hide <name> <project>
                dtrack-mcp connection unhide <name> <project>
                dtrack-mcp connection write <name> <project> allowed|ask|blocked
                dtrack-mcp connection remove <name>

        add and set-key read the API key from stdin (one line): a team key or a service-account
        key with VIEW_PORTFOLIO, VIEW_VULNERABILITY, VIEW_POLICY_VIOLATION and, for assessments,
        VULNERABILITY_ANALYSIS_UPDATE. test reads the version, the key's permissions and the
        product tree and applies the tree. <project> is a path ("Balances / XPR"), "name version"
        or a UUID. write sets the group “Triage write” on that node or leaf (default Blocked).
        """;

    public static async Task<int> RunAsync(string[] args, ConnectionStore store, ServerSettings settings, TextReader input, TextWriter output, TextWriter error,
        Func<HttpMessageHandler>? handler = null, TimeProvider? time = null, CancellationToken ct = default, PermissionStore? permissions = null)
    {
        var rest = args.SkipWhile(a => a != "connection").Skip(1).ToList();
        var verb = rest.FirstOrDefault();
        var positional = rest.Skip(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
        string Option(string name) => rest.SkipWhile(a => a != name).Skip(1).FirstOrDefault() ?? "";
        time ??= TimeProvider.System;

        try
        {
            switch (verb)
            {
                case "list":
                {
                    var all = store.GetAll();
                    if (all.Count == 0)
                    {
                        output.WriteLine("No connection configured.");
                        return 0;
                    }

                    foreach (var i in all)
                    {
                        var caps = i.Detected?.Capabilities;
                        output.WriteLine($"{i.Name}{(i.IsDefault ? " (default)" : "")}  {i.Url}  "
                            + (caps is null ? "not tested yet" : $"Dependency-Track {caps.Version}")
                            + $"  · API key {(store.HasApiKey(i) ? "stored" : "missing")}");
                    }

                    return 0;
                }

                case "add" when positional.Count >= 2:
                {
                    var connection = new Connection
                    {
                        Name = positional[0],
                        Url = positional[1],
                        IsDefault = rest.Contains("--default") || store.GetAll().Count == 0,
                        AllowHttp = rest.Contains("--allow-http"),
                        KeyExpiresAt = DateTimeOffset.TryParse(Option("--expires"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var exp) ? exp : null,
                    };
                    store.Save(connection, null);
                    output.WriteLine($"Connection {connection.Name} saved.");
                    return ReadAndStoreKey(store, connection, input, output, error);
                }

                case "set-key" or "set-token" when positional.Count >= 1:
                {
                    var connection = Find(store, positional[0]);
                    return ReadAndStoreKey(store, connection, input, output, error);
                }

                case "test" when positional.Count >= 1:
                {
                    var connection = Find(store, positional[0]);
                    var result = await new ConnectionTester(store, settings, time, handler).TestAsync(connection, applyHierarchy: true, ct: ct).ConfigureAwait(false);
                    if (!result.Ok)
                    {
                        error.WriteLine(result.Error);
                        return 1;
                    }

                    var caps = result.Capabilities!;
                    output.WriteLine($"{connection.Name}: Dependency-Track {caps.Version}");
                    var identity = result.Identity!;
                    output.WriteLine($"API key: {identity.Kind}{(identity.Name is null ? "" : " " + identity.Name)}");
                    foreach (var p in DtPermissions.Shown)
                    {
                        output.WriteLine($"  {p,-30} {result.Rights!.Value(p)}");
                    }

                    if (result.Rights!.WritesWithCoarseRight)
                    {
                        output.WriteLine("  Note: writing works through VULNERABILITY_ANALYSIS, which may also manage VEX documents; VULNERABILITY_ANALYSIS_UPDATE is enough.");
                    }

                    var leaves = result.Tree.Leaves().Count;
                    var placeholders = result.Tree.All.Count(n => n.IsPlaceholder);
                    output.WriteLine($"Projects visible: {result.Projects.Count} ({leaves} leaves{(placeholders > 0 ? $", {placeholders} parents not visible" : "")})");
                    if (result.Changes.Count > 0)
                    {
                        output.WriteLine($"Hierarchy applied: {result.Changes.Count(c => c.Kind == Core.Hierarchy.HierarchyChangeKind.New)} new, "
                            + $"{result.Changes.Count(c => c.Kind == Core.Hierarchy.HierarchyChangeKind.Moved)} moved, {result.Changes.Count(c => c.Kind == Core.Hierarchy.HierarchyChangeKind.Removed)} removed");
                    }

                    return 0;
                }

                case "hide" or "unhide" when positional.Count >= 2:
                {
                    var connection = Find(store, positional[0]);
                    var (key, label) = ResolveProject(store, connection, positional[1]);
                    store.Update(connection.Id, i =>
                    {
                        i.HiddenProjects.RemoveAll(p => p.Equals(key, StringComparison.OrdinalIgnoreCase));
                        if (verb == "hide")
                        {
                            i.HiddenProjects.Add(key);
                        }
                    });
                    output.WriteLine(verb == "hide" ? $"{label} and everything below it is now not visible on {connection.Name}." : $"{label} is visible again on {connection.Name}.");
                    return 0;
                }

                case "write" when permissions is not null && positional.Count >= 3 && WriteMode(positional[2]) is { } mode:
                {
                    var connection = Find(store, positional[0]);
                    var (key, label) = ResolveProject(store, connection, positional[1]);
                    permissions.Update(s =>
                    {
                        var p = s.ForProject(connection.Id, key);
                        p.Groups[ToolGroup.TriageWrite] = mode;
                        p.Label = label;
                    });
                    output.WriteLine(mode switch
                    {
                        PermissionMode.Allowed => $"Triage write on {label} ({connection.Name}) is Allowed – dtrack_set_analysis and dtrack_copy_analysis run without asking, for everything below it.",
                        PermissionMode.Ask => $"Triage write on {label} ({connection.Name}) is Ask – every write below it needs approval in DTrack MCP Manager.",
                        _ => $"Triage write on {label} ({connection.Name}) is Blocked.",
                    });
                    if (mode != PermissionMode.Blocked && connection.Rights?.Value(DtPermissions.VulnerabilityAnalysisUpdate) == RightValue.No)
                    {
                        output.WriteLine("Note: the API key lacks VULNERABILITY_ANALYSIS_UPDATE – writing stays blocked until the key has it.");
                    }

                    return 0;
                }

                case "remove" when positional.Count >= 1:
                    var removed = store.Find(positional[0]);
                    if (!store.Remove(positional[0]))
                    {
                        error.WriteLine($"Unknown connection “{positional[0]}”.");
                        return 1;
                    }

                    new Core.Hierarchy.HierarchyStore(store.Paths).Delete(removed!.Id);
                    output.WriteLine($"Connection {positional[0]} and its API key removed.");
                    return 0;

                default:
                    error.WriteLine(Usage);
                    return 2;
            }
        }
        catch (Exception ex) when (ex is ConfigurationException or SecretUnreadableException or PlatformNotSupportedException)
        {
            error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static PermissionMode? WriteMode(string value) => value.ToLowerInvariant() switch
    {
        "allowed" => PermissionMode.Allowed,
        "ask" => PermissionMode.Ask,
        "blocked" => PermissionMode.Blocked,
        _ => null,
    };

    private static Connection Find(ConnectionStore store, string name) =>
        store.Find(name) ?? throw new ConfigurationException($"Unknown connection “{name}”. Configured: {string.Join(", ", store.GetAll().Select(i => i.Name))}.");

    /// <summary>A project by path, "name version" or UUID from the applied tree (run "test" first); a UUID works without it.</summary>
    private static (string Uuid, string Label) ResolveProject(ConnectionStore store, Connection connection, string reference)
    {
        var tree = new Core.Hierarchy.HierarchyStore(store.Paths).Load(connection.Id)?.Tree();
        var matches = tree?.Match(reference) ?? [];
        if (matches.Count == 1)
        {
            return (matches[0].Uuid, tree!.PathOf(matches[0].Uuid));
        }

        if (Guid.TryParse(reference, out _))
        {
            return (reference.ToLowerInvariant(), reference);
        }

        throw new ConfigurationException(matches.Count > 1
            ? $"“{reference}” is ambiguous: {string.Join("; ", matches.Take(10).Select(m => tree!.PathOf(m.Uuid)))}. Give the path or the UUID."
            : tree is null ? $"No product tree for {connection.Name} yet – run: dtrack-mcp connection test {connection.Name}" : $"No project “{reference}” on {connection.Name}.");
    }

    private static int ReadAndStoreKey(ConnectionStore store, Connection connection, TextReader input, TextWriter output, TextWriter error)
    {
        if (!OperatingSystem.IsWindows())
        {
            output.WriteLine($"API keys can only be stored on Windows (DPAPI). Here, set {ConnectionStore.KeyVariable(connection)} in the environment.");
            return 0;
        }

        error.Write($"API key for {connection.Name} (input is not shown in the log): ");
        var key = input.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            error.WriteLine("No API key entered – set it later with: dtrack-mcp connection set-key " + connection.Name);
            return 1;
        }

        store.SetApiKey(connection, key);
        output.WriteLine($"API key for {connection.Name} stored encrypted. Check with: dtrack-mcp connection test {connection.Name}");
        return 0;
    }
}
