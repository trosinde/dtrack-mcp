using DTrackMcp.Core.DTrack;

namespace DTrackMcp.Core.Writes;

public static class WriteReasons
{
    public const string AlreadyAssessed = "already assessed";
    public const string ChangedSinceRead = "changed since read";
    public const string NotPresent = "not present";
    public const string ComponentDiffers = "component differs";
    public const string Blocked = "blocked";
    public const string NoChange = "no change";
    public const string NotChanged = "Dependency-Track did not change the analysis";
}

/// <summary>
/// Writes analyses: reads each analysis again, skips findings whose analysis changed since the
/// dry run (stamp), writes the rest one by one with PUT /api/v1/analysis and checks the answer.
/// A write is never repeated.
/// </summary>
public sealed class WriteEngine(IDTrackClient client, IDTrackWriter writer)
{
    public async Task<IReadOnlyList<JobFinding>> ExecuteAsync(IReadOnlyList<PreviewTarget> targets, string? comment, CancellationToken ct)
    {
        var results = new List<JobFinding>();
        foreach (var t in targets)
        {
            if (t.SkipReason is { } skip)
            {
                results.Add(JobFinding.From(t, WriteResult.Skipped, skip));
                continue;
            }

            DtAnalysis now;
            try
            {
                now = await client.GetAnalysisAsync(t.ProjectUuid, t.ComponentUuid, t.VulnerabilityUuid, ct).ConfigureAwait(false);
            }
            catch (DTrackApiException ex)
            {
                results.Add(JobFinding.From(t, WriteResult.Failed, ex.Message));
                continue;
            }

            if (t.Stamp is not null && now.Stamp != t.Stamp)
            {
                results.Add(JobFinding.From(t, WriteResult.Skipped, WriteReasons.ChangedSinceRead));
                continue;
            }

            try
            {
                var after = await writer.SetAnalysisAsync(new AnalysisUpdate
                {
                    ProjectUuid = t.ProjectUuid,
                    ComponentUuid = t.ComponentUuid,
                    VulnerabilityUuid = t.VulnerabilityUuid,
                    State = t.After.State,
                    Justification = t.After.Justification ?? (t.Before.Justification is null ? null : AnalysisValues.NotSet),
                    Response = t.After.Response ?? (t.Before.Response is null ? null : AnalysisValues.NotSet),
                    Details = t.After.Details,
                    Suppressed = t.After.Suppressed,
                    Comment = comment,
                }, ct).ConfigureAwait(false);
                var ok = ReferenceEquals(after, DtAnalysis.None) || after.State == t.After.State;
                results.Add(ok ? JobFinding.From(t, WriteResult.Done, null) : JobFinding.From(t, WriteResult.Failed, WriteReasons.NotChanged));
            }
            catch (DTrackApiException ex)
            {
                results.Add(JobFinding.From(t, WriteResult.Failed, ex.Message));
            }
        }

        return results;
    }
}
