using DTrackMcp.Core.DTrack;
using DTrackMcp.Core.Hierarchy;

namespace DTrackMcp.Core.Connections;

/// <summary>Result of a connection test. <see cref="Error"/> is scrubbed and never contains the API key.</summary>
public sealed record ConnectionTestResult(
    bool Ok,
    ServerCapabilities? Capabilities,
    IReadOnlyList<DtProject> Projects,
    string? Error,
    DTrackErrorKind? ErrorKind = null)
{
    /// <summary>Permissions of the key and its kind (team or service account).</summary>
    public KeyIdentity? Identity { get; init; }

    public KeyRights? Rights { get; init; }

    /// <summary>The live product tree from this test.</summary>
    public ProductTree Tree { get; init; } = ProductTree.Empty;

    /// <summary>Differences to the applied tree (new, moved, removed) – shown before "Apply".</summary>
    public IReadOnlyList<HierarchyChange> Changes { get; init; } = [];

    public static ConnectionTestResult Failed(string error, DTrackErrorKind? kind = null) => new(false, null, [], error, kind);
}

/// <summary>
/// Checks a connection: version (5.x only), the key's permissions (GET /api/v1/user/self/permissions or
/// /api/v1/team/self) and the projects the key can see (the product tree). Updates
/// <see cref="Connection.Detected"/>, <see cref="Connection.Rights"/> and <see cref="Connection.LastAuthFailure"/>
/// in the store and, with <c>applyHierarchy</c>, the applied tree. GET only.
/// Used by "dtrack-mcp connection test" and by the Manager.
/// </summary>
public sealed class ConnectionTester(ConnectionStore store, ServerSettings settings, TimeProvider? time = null, Func<HttpMessageHandler>? handler = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>Tests a stored connection with its stored key, or with <paramref name="apiKey"/> (a new key before saving).</summary>
    public async Task<ConnectionTestResult> TestAsync(Connection connection, string? apiKey = null, bool persist = true, bool applyHierarchy = false, CancellationToken ct = default)
    {
        try
        {
            apiKey ??= store.GetApiKey(connection);
        }
        catch (SecretUnreadableException ex)
        {
            return ConnectionTestResult.Failed(ex.Message);
        }

        var http = new DTrackHttp(connection, apiKey, settings, handler?.Invoke());
        try
        {
            var version = await DTrackClient.DetectAsync(http, ct).ConfigureAwait(false);
            var caps = ServerCapabilities.From(version);
            if (caps.UnsupportedReason is { } reason)
            {
                if (persist)
                {
                    Persist(connection, c => c.Detected = new DetectedServer(version, _time.GetUtcNow()));
                }

                return ConnectionTestResult.Failed(reason, DTrackErrorKind.UnsupportedVersion) with { Capabilities = caps };
            }

            var client = new DTrackClient(http, caps, settings.PageSize, settings.MaxListItems);
            var identity = await client.KeyIdentityAsync(ct).ConfigureAwait(false);
            var now = _time.GetUtcNow();
            var rights = new KeyRights(identity.Permissions, now);
            IReadOnlyList<DtProject> projects = rights.Value(DtPermissions.ViewPortfolio) == RightValue.Yes
                ? await client.ListProjectsAsync(ct).ConfigureAwait(false)
                : [];
            var tree = DTrackSession.BuildTree(projects);
            var hierarchy = new HierarchyStore(store.Paths);
            HierarchySnapshot? applied = null;
            try
            {
                applied = hierarchy.Load(connection.Id);
            }
            catch (ConfigurationException)
            {
            }

            var changes = HierarchyStore.Diff(applied?.Tree(), tree);
            if (persist)
            {
                Persist(connection, c =>
                {
                    c.Detected = new DetectedServer(version, now);
                    c.LastAuthFailure = null;
                    c.Rights = rights;
                });
                if (applyHierarchy && store.GetAll().Any(c => c.Id == connection.Id))
                {
                    hierarchy.Save(connection.Id, tree.All, now);
                }
            }

            return new ConnectionTestResult(true, caps, projects, null) { Identity = identity, Rights = rights, Tree = tree, Changes = changes };
        }
        catch (DTrackApiException ex)
        {
            if (persist && ex.Kind == DTrackErrorKind.Unauthorized)
            {
                Persist(connection, c => c.LastAuthFailure = _time.GetUtcNow());
            }

            return ConnectionTestResult.Failed(SecretScrubber.Scrub(ex.Message, apiKey), ex.Kind);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return ConnectionTestResult.Failed(SecretScrubber.Scrub(ex.Message, apiKey), DTrackErrorKind.Network);
        }
    }

    private void Persist(Connection connection, Action<Connection> change)
    {
        change(connection);
        if (store.GetAll().Any(c => c.Id == connection.Id))
        {
            store.Update(connection.Id, change);
        }
    }
}
