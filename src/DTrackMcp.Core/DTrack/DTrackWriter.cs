using System.Text;
using System.Text.Json.Nodes;

namespace DTrackMcp.Core.DTrack;

/// <summary>New values for the analysis of one finding; null fields are left as they are.</summary>
public sealed record AnalysisUpdate
{
    public required string ProjectUuid { get; init; }

    public required string ComponentUuid { get; init; }

    public required string VulnerabilityUuid { get; init; }

    public string? State { get; init; }

    public string? Justification { get; init; }

    public string? Response { get; init; }

    public string? Details { get; init; }

    public string? Comment { get; init; }

    public bool? Suppressed { get; init; }
}

/// <summary>
/// The only writing access to Dependency-Track: the analysis of a finding (PUT /api/v1/analysis).
/// Used by dtrack_set_analysis and dtrack_copy_analysis only.
/// </summary>
public interface IDTrackWriter
{
    Task<DtAnalysis> SetAnalysisAsync(AnalysisUpdate update, CancellationToken ct);
}

/// <summary>
/// <see cref="IDTrackWriter"/> over the REST API. This file is the only place in src/ that sends
/// a writing request (checked by WriteGuardTests). A PUT is never repeated after a timeout.
/// </summary>
public sealed class DTrackWriter(DTrackHttp http) : IDTrackWriter
{
    private const string Path = "api/v1/analysis";
    private const string WriteHint = "the API key needs VULNERABILITY_ANALYSIS_UPDATE (or VULNERABILITY_ANALYSIS) and access to the project";

    public async Task<DtAnalysis> SetAnalysisAsync(AnalysisUpdate u, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["project"] = u.ProjectUuid,
            ["component"] = u.ComponentUuid,
            ["vulnerability"] = u.VulnerabilityUuid,
        };
        if (u.State is not null)
        {
            body["analysisState"] = u.State;
        }

        if (u.Justification is not null)
        {
            body["analysisJustification"] = u.Justification;
        }

        if (u.Response is not null)
        {
            body["analysisResponse"] = u.Response;
        }

        if (u.Details is not null)
        {
            body["analysisDetails"] = u.Details;
        }

        if (u.Comment is not null)
        {
            body["comment"] = u.Comment;
        }

        if (u.Suppressed is not null)
        {
            body["isSuppressed"] = u.Suppressed;
        }

        var json = body.ToJsonString();
        var response = await http.SendAsync(
            () => new HttpRequestMessage(HttpMethod.Put, Path) { Content = new StringContent(json, Encoding.UTF8, "application/json") },
            Path, WriteHint, ct).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(response.Body) ? DtAnalysis.None : DtJson.Analysis(http.Parse(response.Body, Path));
    }
}
