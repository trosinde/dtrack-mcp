using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using DTrackMcp.Core.Infrastructure;

namespace DTrackMcp.Core.Writes;

public static class WriteResult
{
    public const string Done = "done";
    public const string Skipped = "skipped";
    public const string Failed = "failed";
}

public static class WriteStep
{
    public const string DryRun = "dry run";
    public const string Execute = "execute";
}

/// <summary>One finding of a job: result, reason and the analysis state before and after (never comment or details text).</summary>
public sealed record JobFinding(string Key, string Project, string VulnId, string Component, string Result, string? Reason = null, string? StateBefore = null, string? StateAfter = null)
{
    public static JobFinding From(PreviewTarget t, string result, string? reason) =>
        new(t.Key, t.Path, t.VulnId, t.Component, result, reason, t.Before.State, t.After.State);
}

/// <summary>
/// Record of one write job under jobs\. Holds metadata and finding keys only – never the comment
/// or details text.
/// </summary>
public sealed record WriteJob
{
    public required string JobId { get; init; }

    public DateTimeOffset Time { get; init; }

    public string Client { get; init; } = "";

    /// <summary>Windows user who ran the AI client.</summary>
    public string User { get; init; } = "";

    public string Tool { get; init; } = "";

    public string Step { get; init; } = WriteStep.Execute;

    public string ConnectionId { get; init; } = "";

    public string Connection { get; init; } = "";

    /// <summary>"set ‹not affected› for CVE-2024-1234 in 5 versions of Alpha".</summary>
    public string Summary { get; init; } = "";

    public string? PreviewId { get; init; }

    public IReadOnlyList<JobFinding> Findings { get; init; } = [];

    public int Done => Findings.Count(f => f.Result == WriteResult.Done);

    public int Skipped => Findings.Count(f => f.Result == WriteResult.Skipped);

    public int Failed => Findings.Count(f => f.Result == WriteResult.Failed);

    [JsonIgnore]
    public IReadOnlyList<string> Projects => Findings.Select(f => f.Project).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
}

/// <summary>Job files jobs\&lt;jobId&gt;.json, written atomically; kept 30 days.</summary>
public sealed class JobStore(AppPaths paths, TimeProvider? time = null)
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public static string NewId() => "j-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();

    private string MutexName => $@"Local\DTrackMcp-jobs-{paths.RootHash}";

    public string FileFor(string jobId) => Path.Combine(paths.JobsDirectory, jobId + ".json");

    public void Save(WriteJob job) => FileUtil.WithMutex(MutexName, () =>
    {
        Directory.CreateDirectory(paths.JobsDirectory);
        FileUtil.WriteAllTextAtomic(FileFor(job.JobId), JsonSerializer.Serialize(job, Json.File));
    });

    public WriteJob? Get(string jobId)
    {
        if (jobId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || jobId.Contains("..", StringComparison.Ordinal))
        {
            return null;
        }

        return Read(FileFor(jobId));
    }

    /// <summary>All jobs, newest first.</summary>
    public IReadOnlyList<WriteJob> List()
    {
        if (!Directory.Exists(paths.JobsDirectory))
        {
            return [];
        }

        return Directory.EnumerateFiles(paths.JobsDirectory, "j-*.json")
            .Select(Read)
            .Where(j => j is not null)
            .Select(j => j!)
            .OrderByDescending(j => j.Time)
            .ToList();
    }

    /// <summary>Deletes job files older than 30 days. Returns the number deleted.</summary>
    public int Cleanup()
    {
        if (!Directory.Exists(paths.JobsDirectory))
        {
            return 0;
        }

        var oldest = _time.GetUtcNow() - Retention;
        var deleted = 0;
        foreach (var file in Directory.EnumerateFiles(paths.JobsDirectory, "j-*.json"))
        {
            var time = Read(file)?.Time ?? new DateTimeOffset(File.GetLastWriteTimeUtc(file), TimeSpan.Zero);
            if (time < oldest)
            {
                try
                {
                    File.Delete(file);
                    deleted++;
                }
                catch (IOException)
                {
                }
            }
        }

        return deleted;
    }

    private static WriteJob? Read(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<WriteJob>(File.ReadAllText(file), Json.File) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
