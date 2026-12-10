namespace DTrackMcp.Core;

/// <summary>
/// Locations of the per-user data. Deliberately separate from the program folder
/// (%LOCALAPPDATA%\DTrackMcp\ is the installer root and is removed on uninstall).
/// </summary>
public sealed class AppPaths
{
    public const string DataFolderName = "DTrackMcpData";

    public AppPaths(string root)
    {
        Root = Path.GetFullPath(root);
    }

    /// <summary>%LOCALAPPDATA%\DTrackMcpData, overridable with DTRACKMCP_DATA (tests, portable use).</summary>
    public static AppPaths Default()
    {
        var overridden = Environment.GetEnvironmentVariable("DTRACKMCP_DATA");
        if (!string.IsNullOrWhiteSpace(overridden))
        {
            return new AppPaths(overridden);
        }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new AppPaths(Path.Combine(local, DataFolderName));
    }

    public string Root { get; }

    /// <summary>Connections and project settings, without secrets.</summary>
    public string ConnectionsFile => Path.Combine(Root, "connections.json");

    /// <summary>Tunable limits (timeouts, paging, job size).</summary>
    public string SettingsFile => Path.Combine(Root, "config.json");

    public string PermissionsFile => Path.Combine(Root, "permissions.json");

    public string SecretsDirectory => Path.Combine(Root, "secrets");

    public string LogsDirectory => Path.Combine(Root, "logs");

    /// <summary>One file per write job (finding keys, results, analysis before – never comment or details text).</summary>
    public string JobsDirectory => Path.Combine(Root, "jobs");

    /// <summary>The applied product tree per connection (hierarchy\&lt;id&gt;.json).</summary>
    public string HierarchyDirectory => Path.Combine(Root, "hierarchy");

    public string HierarchyFile(string connectionId) => Path.Combine(HierarchyDirectory, connectionId + ".json");

    public string SecretFile(string connectionId) => Path.Combine(SecretsDirectory, connectionId + ".bin");

    public void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(SecretsDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }

    /// <summary>Short stable hash of the root, used to scope named mutexes per data root.</summary>
    internal string RootHash
    {
        get
        {
            var bytes = System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(Root.ToUpperInvariant()));
            return Convert.ToHexString(bytes, 0, 8);
        }
    }
}
