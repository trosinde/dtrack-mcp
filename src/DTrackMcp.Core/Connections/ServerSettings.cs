using System.Text.Json;
using DTrackMcp.Core.Infrastructure;

namespace DTrackMcp.Core.Connections;

/// <summary>Tunable limits from config.json. Every value has a default; the file is optional.</summary>
public sealed record ServerSettings
{
    public int MaxParallelRequests { get; init; } = 4;

    public int TimeoutSeconds { get; init; } = 30;

    /// <summary>Page size for v1/v2 list calls; every list is paged to the end anyway.</summary>
    public int PageSize { get; init; } = 100;

    /// <summary>Hard cap of items one list call may return before it fails instead of cutting silently.</summary>
    public int MaxListItems { get; init; } = 20_000;

    /// <summary>Findings one answer of dtrack_get_findings carries per page (the AI pages on with "page").</summary>
    public int FindingsPageSize { get; init; } = 200;

    /// <summary>Leaves one call may cover (a node with more leaves fails with a hint to narrow it).</summary>
    public int MaxLeavesPerCall { get; init; } = 500;

    /// <summary>Findings one write job may change (dtrack_set_analysis, dtrack_copy_analysis); the Manager's "Max findings per job".</summary>
    public int MaxWriteFindings { get; init; } = 100;

    /// <summary>Minutes a dry-run preview can be executed.</summary>
    public int PreviewMinutes { get; init; } = 15;

    public static ServerSettings Load(AppPaths paths)
    {
        if (!File.Exists(paths.SettingsFile))
        {
            return new ServerSettings();
        }

        try
        {
            return JsonSerializer.Deserialize<ServerSettings>(File.ReadAllText(paths.SettingsFile), Json.File) ?? new ServerSettings();
        }
        catch (JsonException ex)
        {
            throw new ConfigurationException($"config.json is invalid: {ex.Message}", ex);
        }
    }

    /// <summary>Writes config.json (the Manager's "Max findings per job"); other values are kept.</summary>
    public void Save(AppPaths paths)
    {
        Directory.CreateDirectory(paths.Root);
        FileUtil.WriteAllTextAtomic(paths.SettingsFile, JsonSerializer.Serialize(this, Json.File));
    }
}
