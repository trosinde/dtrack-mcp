using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace DTrackMcp.Core.Writes;

/// <summary>Analysis values of one finding, before or after a write. Details text is kept in memory only.</summary>
public sealed record AnalysisValuesSet(string State, string? Justification, string? Response, bool Suppressed, string? Details);

/// <summary>One finding a write job targets, as read by the dry run.</summary>
public sealed record PreviewTarget
{
    public required string ProjectUuid { get; init; }

    /// <summary>"Atlas / Alpha / Alpha 3.2".</summary>
    public required string Path { get; init; }

    public string? Version { get; init; }

    public required string ComponentUuid { get; init; }

    /// <summary>"group:name@version".</summary>
    public required string Component { get; init; }

    public required string VulnerabilityUuid { get; init; }

    public required string VulnId { get; init; }

    /// <summary>Analysis stamp seen by the dry run (or passed by the AI); a different stamp at execution skips the finding.</summary>
    public string? Stamp { get; init; }

    public required AnalysisValuesSet Before { get; init; }

    public required AnalysisValuesSet After { get; init; }

    /// <summary>Why the finding will not be written (already assessed, not present, component differs, blocked); null = it will be written.</summary>
    public string? SkipReason { get; init; }

    public string Key => ComponentUuid + ":" + VulnerabilityUuid;

    /// <summary>"state NOT_SET → NOT_AFFECTED; justification – → CODE_NOT_REACHABLE".</summary>
    public string Changes => WriteText.Changes(Before, After);
}

/// <summary>
/// Result of a dry run. Lives only in the memory of the server process that made it, so it is
/// bound to that process and its client. Comment and details text are kept here and in the approval request only.
/// </summary>
public sealed record WritePreview
{
    public required string Id { get; init; }

    public required string Tool { get; init; }

    /// <summary>"set ‹not affected› for CVE-2024-1234 in 5 versions of Alpha".</summary>
    public required string Phrase { get; init; }

    /// <summary>Comment as written to Dependency-Track (the attribution line included).</summary>
    public string? Comment { get; init; }

    public required string ConnectionId { get; init; }

    public required string ConnectionName { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset ExpiresAt { get; init; }

    public required IReadOnlyList<PreviewTarget> Targets { get; init; }

    /// <summary>dtrack_copy_analysis: path of the source release.</summary>
    public string? Source { get; init; }

    public IReadOnlyList<PreviewTarget> ToWrite => Targets.Where(t => t.SkipReason is null).ToList();

    public IReadOnlyList<string> Projects => ToWrite.Select(f => f.Path).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
}

/// <summary>Previews of this process: valid until <see cref="WritePreview.ExpiresAt"/>, executed at most once.</summary>
public sealed class PreviewStore(TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, WritePreview> _previews = new(StringComparer.OrdinalIgnoreCase);

    public static string NewId() => "p-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();

    public void Add(WritePreview preview)
    {
        Purge();
        _previews[preview.Id] = preview;
    }

    /// <summary>The preview if it exists and has not expired; does not consume it.</summary>
    public WritePreview? Peek(string id)
    {
        Purge();
        return _previews.TryGetValue(id, out var p) ? p : null;
    }

    /// <summary>Removes and returns the preview; null when unknown, expired or already used.</summary>
    public WritePreview? Take(string id)
    {
        Purge();
        return _previews.TryRemove(id, out var p) && p.ExpiresAt > _time.GetUtcNow() ? p : null;
    }

    private void Purge()
    {
        var now = _time.GetUtcNow();
        foreach (var (id, p) in _previews)
        {
            if (p.ExpiresAt <= now)
            {
                _previews.TryRemove(id, out _);
            }
        }
    }
}

public static class WriteText
{
    public static string Changes(AnalysisValuesSet before, AnalysisValuesSet after)
    {
        var parts = new List<string>();
        void Add(string field, string? a, string? b)
        {
            if (!string.Equals(a, b, StringComparison.Ordinal))
            {
                parts.Add($"{field} {a ?? "–"} → {b ?? "–"}");
            }
        }

        Add("state", before.State, after.State);
        Add("justification", before.Justification, after.Justification);
        Add("response", before.Response, after.Response);
        Add("suppressed", before.Suppressed ? "yes" : "no", after.Suppressed ? "yes" : "no");
        if (!string.Equals(before.Details, after.Details, StringComparison.Ordinal))
        {
            parts.Add(string.IsNullOrEmpty(before.Details) ? "details added" : "details changed");
        }

        return parts.Count == 0 ? "comment only" : string.Join("; ", parts);
    }

    /// <summary>"‹not affected›" from NOT_AFFECTED.</summary>
    public static string StateName(string state) => "‹" + state.ToLowerInvariant().Replace('_', ' ') + "›";
}
