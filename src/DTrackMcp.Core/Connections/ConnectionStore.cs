using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DTrackMcp.Core.Infrastructure;

namespace DTrackMcp.Core.Connections;

/// <summary>
/// Reads and writes connections.json and the encrypted API keys. Re-reads the file when it changed
/// (the Manager edits it while servers run).
/// </summary>
public sealed class ConnectionStore
{
    public const string KeyVariablePrefix = "DTRACKMCP_KEY_";

    private readonly object _gate = new();
    private readonly ISecretProtector _protector;
    private ConnectionFile _cache = new();
    private (DateTime, long)? _stamp;

    public ConnectionStore(AppPaths paths, ISecretProtector protector)
    {
        Paths = paths;
        _protector = protector;
    }

    public AppPaths Paths { get; }

    private string MutexName => $@"Local\DTrackMcp-connections-{Paths.RootHash}";

    public IReadOnlyList<Connection> GetAll()
    {
        lock (_gate)
        {
            var fi = new FileInfo(Paths.ConnectionsFile);
            (DateTime, long)? stamp = fi.Exists ? (fi.LastWriteTimeUtc, fi.Length) : null;
            if (stamp != _stamp)
            {
                _cache = Read();
                _stamp = stamp;
            }

            return _cache.Connections.Select(i => i.Clone()).ToList();
        }
    }

    /// <summary>Finds a connection by name (case-insensitive); without a name the default or the only one.</summary>
    public Connection? Find(string? name)
    {
        var all = GetAll();
        if (string.IsNullOrWhiteSpace(name))
        {
            return all.FirstOrDefault(i => i.IsDefault) ?? (all.Count == 1 ? all[0] : null);
        }

        return all.FirstOrDefault(i => string.Equals(i.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Adds or replaces a connection (matched by ID); stores the API key when given.</summary>
    public void Save(Connection connection, string? apiKey)
    {
        Validate(connection);
        Mutate(file =>
        {
            if (file.Connections.Any(i => i.Id != connection.Id && string.Equals(i.Name, connection.Name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ConfigurationException($"A connection named “{connection.Name}” already exists.");
            }

            file.Connections.RemoveAll(i => i.Id == connection.Id);
            if (connection.IsDefault)
            {
                file.Connections.ForEach(i => i.IsDefault = false);
            }

            file.Connections.Add(connection.Clone());
        });

        if (apiKey is not null)
        {
            SetApiKey(connection, apiKey);
        }
    }

    public void Update(string id, Action<Connection> change) => Mutate(file =>
    {
        var i = file.Connections.FirstOrDefault(x => x.Id == id) ?? throw new ConfigurationException($"Connection {id} not found.");
        change(i);
    });

    public bool Remove(string name)
    {
        var found = Find(name);
        if (found is null)
        {
            return false;
        }

        Mutate(file => file.Connections.RemoveAll(i => i.Id == found.Id));
        var secret = Paths.SecretFile(found.Id);
        if (File.Exists(secret))
        {
            File.Delete(secret);
        }

        return true;
    }

    public void SetApiKey(Connection connection, string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ConfigurationException("API key is empty.");
        }

        Paths.EnsureCreated();
        var blob = _protector.Protect(Encoding.UTF8.GetBytes(apiKey.Trim()));
        FileUtil.WriteAllBytesAtomic(Paths.SecretFile(connection.Id), blob);
    }

    public bool HasApiKey(Connection connection) =>
        File.Exists(Paths.SecretFile(connection.Id)) || EnvironmentKey(connection) is not null;

    /// <summary>The decrypted API key; falls back to DTRACKMCP_KEY_&lt;NAME&gt; (CI, containers).</summary>
    /// <exception cref="SecretUnreadableException">No token stored or it cannot be decrypted.</exception>
    public string GetApiKey(Connection connection)
    {
        var file = Paths.SecretFile(connection.Id);
        if (File.Exists(file))
        {
            try
            {
                return Encoding.UTF8.GetString(_protector.Unprotect(File.ReadAllBytes(file)));
            }
            catch (CryptographicException ex)
            {
                return EnvironmentKey(connection) ?? throw new SecretUnreadableException(connection.Name, ex);
            }
        }

        return EnvironmentKey(connection) ?? throw new SecretUnreadableException(connection.Name);
    }

    public static string KeyVariable(Connection connection) =>
        KeyVariablePrefix + new string(connection.Name.ToUpperInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray());

    private static string? EnvironmentKey(Connection connection) =>
        Environment.GetEnvironmentVariable(KeyVariable(connection)) is { Length: > 0 } t ? t.Trim() : null;

    private static void Validate(Connection connection)
    {
        if (string.IsNullOrWhiteSpace(connection.Name) || connection.Name.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
        {
            throw new ConfigurationException("Connection name: letters, digits, “-” and “_” only, e.g. PROD.");
        }

        if (!Uri.TryCreate(connection.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            throw new ConfigurationException($"“{connection.Url}” is not a valid URL – e.g. https://dtrack.example.local");
        }

        if (uri.Scheme == "http" && !connection.AllowHttp)
        {
            throw new ConfigurationException("Plain HTTP sends the API key unencrypted – confirm it explicitly for this connection (--allow-http).");
        }

        connection.Url = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }

    private void Mutate(Action<ConnectionFile> change)
    {
        FileUtil.WithMutex(MutexName, () =>
        {
            lock (_gate)
            {
                var file = Read();
                change(file);
                Paths.EnsureCreated();
                FileUtil.WriteAllTextAtomic(Paths.ConnectionsFile, JsonSerializer.Serialize(file, Json.File));
                _stamp = null;
            }
        });
    }

    private ConnectionFile Read()
    {
        if (!File.Exists(Paths.ConnectionsFile))
        {
            return new ConnectionFile();
        }

        try
        {
            return JsonSerializer.Deserialize<ConnectionFile>(File.ReadAllText(Paths.ConnectionsFile), Json.File) ?? new ConnectionFile();
        }
        catch (JsonException ex)
        {
            throw new ConfigurationException($"connections.json is invalid: {ex.Message}", ex);
        }
    }
}
