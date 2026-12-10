using DTrackMcp.Core.Connections;
using DTrackMcp.Core.Hierarchy;
using DTrackMcp.Core.Permissions;

namespace DTrackMcp.Core.DTrack;

/// <summary>The live product tree of a connection plus the applied one the permission paths come from.</summary>
public sealed record TreeView(ProductTree Live, ProductTree? Applied, IReadOnlyList<DtProject> Projects)
{
    /// <summary>Permission scope of a project: the applied path when the project is in the applied tree, else the live chain.</summary>
    public ProjectScope Scope(string uuid)
    {
        var tree = Applied?.Find(uuid) is { IsPlaceholder: false } ? Applied : Live;
        var scope = ProjectScope.From(tree, uuid);
        return scope with { Path = Live.Find(uuid) is null ? scope.Path : Live.PathOf(uuid) };
    }

    public string PathOf(string uuid) => Live.PathOf(uuid);

    public DtProject? Project(string uuid) => Projects.FirstOrDefault(p => p.Uuid.Equals(uuid, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Everything one server process knows about one connection: the client and the writer. Nothing about
/// findings or analyses is cached; the project list is read per call.
/// </summary>
public sealed class DTrackSession
{
    private readonly HierarchyStore? _hierarchy;

    public DTrackSession(Connection connection, IDTrackClient client, ServerSettings settings, IDTrackWriter? writer = null, HierarchyStore? hierarchy = null)
    {
        Connection = connection;
        Client = client;
        Writer = writer ?? client as IDTrackWriter;
        Settings = settings;
        _hierarchy = hierarchy;
    }

    /// <summary>The connection as last read from connections.json (hidden projects can change at runtime).</summary>
    public Connection Connection { get; internal set; }

    public IDTrackClient Client { get; }

    /// <summary>Write access for the Triage write tools; null when the session cannot write.</summary>
    public IDTrackWriter? Writer { get; }

    public ServerSettings Settings { get; }

    public ServerCapabilities Capabilities => Client.Capabilities;

    /// <summary>Reads all projects the key can see and builds the tree (placeholders for invisible parents).</summary>
    public async Task<TreeView> TreeAsync(CancellationToken ct)
    {
        var projects = await Client.ListProjectsAsync(ct).ConfigureAwait(false);
        HierarchySnapshot? applied = null;
        try
        {
            applied = _hierarchy?.Load(Connection.Id);
        }
        catch (ConfigurationException)
        {
            // A broken snapshot is ignored; the live chain applies.
        }

        return new TreeView(BuildTree(projects), applied?.Tree(), projects);
    }

    public static ProductTree BuildTree(IReadOnlyList<DtProject> projects)
    {
        var known = new HashSet<string>(projects.Select(p => p.Uuid), StringComparer.OrdinalIgnoreCase);
        var placeholders = projects
            .Where(p => p.ParentUuid is not null && !known.Contains(p.ParentUuid))
            .GroupBy(p => p.ParentUuid!, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Select(p => new ProjectNode(p.ParentUuid!, p.ParentName ?? "(not visible)", p.ParentVersion, null, IsPlaceholder: true));
        return new ProductTree(projects.Select(p => p.ToNode()).Concat(placeholders));
    }
}

/// <summary>Creates (once per process and connection) the session; detects the version on first use.</summary>
public interface IDTrackSessionFactory
{
    Task<DTrackSession> GetAsync(Connection connection, string apiKey, CancellationToken ct);
}

public sealed class DTrackSessionFactory(ConnectionStore store, ServerSettings settings, TimeProvider? time = null, Func<HttpMessageHandler>? handler = null)
    : IDTrackSessionFactory
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, (string Fingerprint, DTrackSession Session)> _sessions = [];

    /// <summary>Forgets every session ("Restart" in the Manager): the next call detects the version again.</summary>
    public void ClearCaches()
    {
        _gate.Wait();
        try
        {
            _sessions.Clear();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<DTrackSession> GetAsync(Connection connection, string apiKey, CancellationToken ct)
    {
        var fingerprint = connection.Url + "|" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(apiKey)));
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_sessions.TryGetValue(connection.Id, out var s) && s.Fingerprint == fingerprint)
            {
                s.Session.Connection = connection;
                return s.Session;
            }

            var http = new DTrackHttp(connection, apiKey, settings, handler?.Invoke());
            var version = await DTrackClient.DetectAsync(http, ct).ConfigureAwait(false);
            var caps = ServerCapabilities.From(version);
            if (connection.Detected is null || connection.Detected.Version != version)
            {
                var detected = new DetectedServer(version, _time.GetUtcNow());
                connection.Detected = detected;
                TryUpdate(connection.Id, c => c.Detected = detected);
            }

            if (caps.UnsupportedReason is { } reason)
            {
                throw new DTrackApiException(DTrackErrorKind.UnsupportedVersion, $"{connection.Name}: {reason}");
            }

            var connectionId = connection.Id;
            var warned = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
            http.Deprecated += path =>
            {
                // Once per path and process: the header comes with every answer.
                if (!warned.TryAdd(DeprecationKey(path), true))
                {
                    return;
                }

                var text = $"{path} ({_time.GetUtcNow():yyyy-MM-dd})";
                Console.Error.WriteLine($"Warning: Dependency-Track ({connection.Name}) reports {path} as deprecated.");
                TryUpdate(connectionId, c => c.LastDeprecation = text);
            };

            var client = new DTrackClient(http, caps, settings.PageSize, settings.MaxListItems);
            var session = new DTrackSession(connection, client, settings, new DTrackWriter(http), new HierarchyStore(store.Paths));
            _sessions[connection.Id] = (fingerprint, session);
            return session;
        }
        finally
        {
            _gate.Release();
        }
    }

    private void TryUpdate(string id, Action<Connection> change)
    {
        try
        {
            // Changing connections.json makes every server re-check its tool list (list_changed).
            store.Update(id, change);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or ConfigurationException)
        {
        }
    }

    /// <summary>"api/v1/finding/project/&lt;uuid&gt;" and the same for another project count as one endpoint.</summary>
    internal static string DeprecationKey(string path) =>
        System.Text.RegularExpressions.Regex.Replace(path, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", "{uuid}");
}
