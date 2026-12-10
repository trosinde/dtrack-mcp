namespace DTrackSimulator;

/// <summary>What an API key may see and do on the simulator.</summary>
/// <param name="Kind">"team" or "service account" (answers /api/v1/team/self or /api/v1/user/self/permissions).</param>
/// <param name="Visible">Project UUIDs the key sees (portfolio access control); null = all.</param>
public sealed record KeyProfile(string Name, string Kind, IReadOnlyList<string> Permissions, IReadOnlySet<string>? Visible = null, bool Expired = false);

/// <summary>Variant of the simulated server. All values are placeholders; nothing here belongs to a real server.</summary>
public sealed record SimulatorOptions
{
    /// <summary>Well-known API keys of the simulator. They are fake and only valid here.</summary>
    public const string TeamKey = "odt_simTeamKey0000000000000000001";
    public const string ReadOnlyKey = "odt_simReadOnly00000000000000002";
    public const string PacKey = "odt_simServiceAcc0000000000000003";
    public const string ExpiredKey = "odt_simExpired000000000000000004";

    public static readonly string[] AllRights = ["VIEW_PORTFOLIO", "VIEW_VULNERABILITY", "VIEW_POLICY_VIOLATION", "VULNERABILITY_ANALYSIS_UPDATE"];

    /// <summary>Version as /api/version answers it, e.g. 5.2.3, 5.0.0 or 4.12.7.</summary>
    public string Version { get; init; } = "5.2.3";

    public IReadOnlyDictionary<string, KeyProfile> Keys { get; init; } = new Dictionary<string, KeyProfile>
    {
        [TeamKey] = new("Security Team", "team", AllRights),
        [ReadOnlyKey] = new("Readers", "team", ["VIEW_PORTFOLIO", "VIEW_VULNERABILITY", "VIEW_POLICY_VIOLATION"]),
        [PacKey] = new("mcp-reader", "service account", AllRights, SimData.PacVisible),
        [ExpiredKey] = new("Old", "team", AllRights, Expired: true),
    };

    /// <summary>The server's own cap of v1 page sizes (simulates a server that returns fewer items than asked).</summary>
    public int MaxPageSize { get; init; } = 1000;

    /// <summary>Mark GET /api/v1/finding/project as deprecated (X-API-Deprecated: true).</summary>
    public bool DeprecateFindings { get; init; }

    /// <summary>Extra generated leaves under "Bulk" (paging tests); 0 = none.</summary>
    public int BulkProjects { get; init; }

    /// <summary>Delay added to every answer.</summary>
    public TimeSpan Latency { get; init; } = TimeSpan.Zero;

    public int Major => int.TryParse(Version.Split('.')[0], out var m) ? m : 0;

    public bool HasServiceAccounts => Major > 5 || (Major == 5 && int.TryParse(Version.Split('.').ElementAtOrDefault(1), out var n) && n >= 2);
}
