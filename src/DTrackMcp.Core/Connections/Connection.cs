using System.Text.Json.Serialization;
using DTrackMcp.Core.DTrack;

namespace DTrackMcp.Core.Connections;

/// <summary>One Dependency-Track instance. Holds no secret: the API key lives DPAPI-encrypted under secrets\.</summary>
public sealed class Connection
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Short name used by the tools' "connection" parameter, e.g. "PROD".</summary>
    public string Name { get; set; } = "";

    /// <summary>Base URL of the API server without trailing slash, e.g. https://dtrack.example.local.</summary>
    public string Url { get; set; } = "";

    /// <summary>Plain HTTP was confirmed explicitly for this connection (test servers only).</summary>
    public bool AllowHttp { get; set; }

    public bool IsDefault { get; set; }

    /// <summary>Expiry of the stored API key as reported by Dependency-Track or entered; null = no expiry / unknown.</summary>
    public DateTimeOffset? KeyExpiresAt { get; set; }

    /// <summary>Days before expiry from which the Manager warns (yellow, tray reminder).</summary>
    public int ReminderDays { get; set; } = 7;

    /// <summary>Version seen on the last connection test or server start.</summary>
    public DetectedServer? Detected { get; set; }

    /// <summary>
    /// Projects (nodes or leaves, by UUID) marked not visible: every call for them and everything below is
    /// refused with "no access". The Manager can only narrow what the key sees, never widen it.
    /// </summary>
    public List<string> HiddenProjects { get; set; } = [];

    /// <summary>
    /// Add "Set by &lt;user&gt; via &lt;client&gt; (DTrack MCP)" to every assessment change. The key is shared,
    /// so Dependency-Track cannot tell who changed what; this comment can. Default on.
    /// </summary>
    public bool AuditComment { get; set; } = true;

    /// <summary>Permissions of the API key as found by the last connection test; null = not checked yet.</summary>
    public KeyRights? Rights { get; set; }

    /// <summary>Last 401 from Dependency-Track; cleared by the next successful call.</summary>
    public DateTimeOffset? LastAuthFailure { get; set; }

    /// <summary>Last API call Dependency-Track reported as deprecated (path and time), shown in the Manager.</summary>
    public string? LastDeprecation { get; set; }

    [JsonIgnore]
    public Uri BaseUri => new(Url.TrimEnd('/') + "/");

    public bool IsHidden(string uuid) => HiddenProjects.Contains(uuid, StringComparer.OrdinalIgnoreCase);

    /// <summary>True when the project or one of its parents is marked not visible.</summary>
    public bool IsHidden(IEnumerable<string> chain) => chain.Any(IsHidden);

    public Connection Clone() => new()
    {
        Id = Id,
        Name = Name,
        Url = Url,
        AllowHttp = AllowHttp,
        IsDefault = IsDefault,
        KeyExpiresAt = KeyExpiresAt,
        ReminderDays = ReminderDays,
        Detected = Detected,
        HiddenProjects = [.. HiddenProjects],
        Rights = Rights,
        AuditComment = AuditComment,
        LastAuthFailure = LastAuthFailure,
        LastDeprecation = LastDeprecation,
    };
}

/// <summary>Version of a Dependency-Track API server as detected (GET /api/version).</summary>
public sealed record DetectedServer(string Version, DateTimeOffset DetectedAt)
{
    [JsonIgnore]
    public ServerCapabilities Capabilities => ServerCapabilities.From(Version);
}

/// <summary>Content of connections.json.</summary>
public sealed class ConnectionFile
{
    public int Version { get; set; } = 1;

    public List<Connection> Connections { get; set; } = [];
}
