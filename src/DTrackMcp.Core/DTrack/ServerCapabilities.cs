namespace DTrackMcp.Core.DTrack;

/// <summary>What one Dependency-Track version offers. Only 5.x is supported; 4.x is refused.</summary>
public sealed record ServerCapabilities(string Version, int Major, int Minor)
{
    public const int MinimumMajor = 5;

    /// <summary>Service-account API keys with their own permissions (5.2+).</summary>
    public bool HasServiceAccounts => Major > 5 || (Major == 5 && Minor >= 2);

    /// <summary>GET /api/v2/components with name/group/purl filters (5.0+).</summary>
    public bool HasV2Components => Major >= 5;

    /// <summary>GET /api/v2/projects (5.3+); the hierarchy is read from v1 before.</summary>
    public bool HasV2Projects => Major > 5 || (Major == 5 && Minor >= 3);

    public bool IsSupported => Major >= MinimumMajor;

    /// <summary>Message when the version is too old (shown by the tools and the connection test).</summary>
    public string? UnsupportedReason => IsSupported
        ? null
        : $"Dependency-Track {Version} is not supported – the server needs Dependency-Track {MinimumMajor}.x or newer.";

    /// <summary>Features this instance lacks, for the server instructions.</summary>
    public IReadOnlyList<string> Missing => HasServiceAccounts ? [] : ["service-account API keys (5.2+)"];

    public static ServerCapabilities From(string version)
    {
        var core = version.Split('-', '+')[0];
        var parts = core.Split('.');
        var major = parts.Length > 0 && int.TryParse(parts[0], out var a) ? a : 0;
        var minor = parts.Length > 1 && int.TryParse(parts[1], out var b) ? b : 0;
        return new ServerCapabilities(version, major, minor);
    }
}
