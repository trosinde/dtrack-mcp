using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using DTrackMcp.Core.Hierarchy;

namespace DTrackMcp.Core.DTrack;

/// <summary>Finding counts of a project per severity (from the project list's metrics).</summary>
public sealed record SeverityCounts(long Critical, long High, long Medium, long Low, long Unassigned)
{
    public long Total => Critical + High + Medium + Low + Unassigned;
}

/// <summary>One project from GET /api/v1/project.</summary>
public sealed record DtProject(
    string Uuid,
    string Name,
    string? Version,
    string? ParentUuid,
    bool Active,
    bool HasChildren,
    DateTimeOffset? LastBomImport,
    IReadOnlyList<string> Tags,
    SeverityCounts? Metrics,
    bool? IsLatest = null,
    string? ParentName = null,
    string? ParentVersion = null)
{
    public ProjectNode ToNode() => new(Uuid, Name, Version, ParentUuid, Active) { Tags = Tags, LastBomImport = LastBomImport, ParentName = ParentName, ParentVersion = ParentVersion };
}

public sealed record DtComponent(string Uuid, string Name, string? Group, string? Version, string? Purl)
{
    /// <summary>"group:name@version" or "name@version".</summary>
    public string Display => (string.IsNullOrEmpty(Group) ? Name : $"{Group}:{Name}") + (string.IsNullOrEmpty(Version) ? "" : "@" + Version);
}

/// <summary>An alias of a vulnerability ("CVE-2024-1234" from NVD, "GHSA-…" from GITHUB …).</summary>
public sealed record DtAlias(string Source, string VulnId);

public sealed record DtVulnerability
{
    public required string Uuid { get; init; }

    public required string Source { get; init; }

    public required string VulnId { get; init; }

    public string? Title { get; init; }

    public string? Description { get; init; }

    public string? Detail { get; init; }

    public string? Recommendation { get; init; }

    public string? References { get; init; }

    public string? Severity { get; init; }

    public double? CvssV3Score { get; init; }

    public string? CvssV3Vector { get; init; }

    public double? CvssV4Score { get; init; }

    public string? CvssV4Vector { get; init; }

    public double? EpssScore { get; init; }

    public double? EpssPercentile { get; init; }

    public bool? IsKev { get; init; }

    public DateTimeOffset? Published { get; init; }

    public DateTimeOffset? Updated { get; init; }

    public IReadOnlyList<string> Cwes { get; init; } = [];

    public IReadOnlyList<DtAlias> Aliases { get; init; } = [];

    public string? VulnerableVersions { get; init; }

    public string? PatchedVersions { get; init; }
}

/// <summary>State of an analysis as the finding list carries it (state, suppressed, details only).</summary>
public sealed record DtFindingAnalysis(string? State, bool Suppressed, string? Details);

/// <summary>One finding: a vulnerability in a component of one project.</summary>
public sealed record DtFinding(string ProjectUuid, DtComponent Component, DtVulnerability Vulnerability, DtFindingAnalysis Analysis)
{
    /// <summary>Key the AI can pass back: "componentUuid:vulnerabilityUuid".</summary>
    public string Key => Component.Uuid + ":" + Vulnerability.Uuid;

    public string State => Analysis.State ?? AnalysisValues.NotSet;
}

/// <summary>One project from GET /api/v1/vulnerability/source/{s}/vuln/{id}/projects.</summary>
public sealed record DtAffectedProject(string Uuid, string Name, string? Version, bool Active, IReadOnlyList<string> AffectedComponentUuids);

public sealed record DtComment(DateTimeOffset? Time, string? Commenter, string Text);

/// <summary>Full analysis of one finding (GET /api/v1/analysis).</summary>
public sealed record DtAnalysis(
    string State,
    string? Justification,
    string? Response,
    string? Details,
    bool Suppressed,
    IReadOnlyList<DtComment> Comments)
{
    public static readonly DtAnalysis None = new(AnalysisValues.NotSet, null, null, null, false, []);

    /// <summary>
    /// Read stamp for the overwrite protection: changes whenever state, justification, response, details,
    /// suppression or the comment trail change.
    /// </summary>
    public string Stamp
    {
        get
        {
            var text = string.Join("\u001f", State, Justification, Response, Details, Suppressed, Comments.Count, Comments.LastOrDefault()?.Time?.ToUnixTimeMilliseconds());
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)), 0, 6).ToLowerInvariant();
        }
    }
}

/// <summary>One policy violation (GET /api/v1/violation/project/{uuid}).</summary>
public sealed record DtViolation(
    string Uuid,
    string Type,
    string? State,
    DtComponent? Component,
    string? Policy,
    string? Condition,
    string? AnalysisState,
    bool Suppressed,
    DateTimeOffset? Timestamp,
    string? Text);

/// <summary>One component from GET /api/v2/components with the project that contains it.</summary>
public sealed record DtComponentHit(DtComponent Component, string ProjectUuid, string ProjectName, string? ProjectVersion);

/// <summary>Allowed analysis values (checked before anything is sent).</summary>
public static class AnalysisValues
{
    public const string NotSet = "NOT_SET";
    public const string InTriage = "IN_TRIAGE";
    public const string NotAffected = "NOT_AFFECTED";
    public const string FalsePositive = "FALSE_POSITIVE";

    public static readonly IReadOnlyList<string> States = [NotSet, InTriage, "EXPLOITABLE", FalsePositive, NotAffected, "RESOLVED"];

    public static readonly IReadOnlyList<string> Justifications =
    [
        "CODE_NOT_PRESENT", "CODE_NOT_REACHABLE", "REQUIRES_CONFIGURATION", "REQUIRES_DEPENDENCY", "REQUIRES_ENVIRONMENT",
        "PROTECTED_BY_COMPILER", "PROTECTED_AT_RUNTIME", "PROTECTED_AT_PERIMETER", "PROTECTED_BY_MITIGATING_CONTROL",
    ];

    public static readonly IReadOnlyList<string> Responses = ["CAN_NOT_FIX", "WILL_NOT_FIX", "UPDATE", "ROLLBACK", "WORKAROUND_AVAILABLE"];

    public static readonly IReadOnlyList<string> Severities = ["CRITICAL", "HIGH", "MEDIUM", "LOW", "INFO", "UNASSIGNED"];

    /// <summary>An assessment a copy does not overwrite without "overwrite".</summary>
    public static bool IsAssessed(string? state) => state is not null && state != NotSet && state != InTriage;

    public static int SeverityRank(string? severity) => severity?.ToUpperInvariant() switch
    {
        "CRITICAL" => 0,
        "HIGH" => 1,
        "MEDIUM" => 2,
        "LOW" => 3,
        "INFO" => 4,
        _ => 5,
    };
}

/// <summary>Vulnerability sources and how an ID maps to one.</summary>
public static class VulnSources
{
    public static readonly IReadOnlyList<string> All = ["NVD", "GITHUB", "OSV", "SNYK", "OSSINDEX", "VULNDB", "INTERNAL"];

    /// <summary>
    /// Sources to try for an ID: "NVD:CVE-…" names it, CVE-… is NVD, GHSA-… is GITHUB, sonatype-… OSSINDEX,
    /// SNYK-… SNYK; anything else is tried in OSV, then INTERNAL.
    /// </summary>
    public static IReadOnlyList<(string Source, string VulnId)> Candidates(string id)
    {
        var t = id.Trim();
        var colon = t.IndexOf(':');
        if (colon > 0 && All.Contains(t[..colon].ToUpperInvariant()))
        {
            return [(t[..colon].ToUpperInvariant(), t[(colon + 1)..].Trim())];
        }

        var upper = t.ToUpperInvariant();
        if (upper.StartsWith("CVE-", StringComparison.Ordinal))
        {
            return [("NVD", upper), ("OSV", upper)];
        }

        if (upper.StartsWith("GHSA-", StringComparison.Ordinal))
        {
            return [("GITHUB", "GHSA-" + t[5..].ToLowerInvariant()), ("OSV", "GHSA-" + t[5..].ToLowerInvariant())];
        }

        if (upper.StartsWith("SONATYPE-", StringComparison.Ordinal))
        {
            return [("OSSINDEX", t)];
        }

        if (upper.StartsWith("SNYK-", StringComparison.Ordinal))
        {
            return [("SNYK", t)];
        }

        return [("OSV", t), ("INTERNAL", t)];
    }

    /// <summary>Source of an alias field in the v1 alias objects.</summary>
    internal static readonly IReadOnlyList<(string Field, string Source)> AliasFields =
    [
        ("cveId", "NVD"), ("ghsaId", "GITHUB"), ("osvId", "OSV"), ("snykId", "SNYK"), ("sonatypeId", "OSSINDEX"),
        ("vulnDbId", "VULNDB"), ("gsdId", "GSD"), ("internalId", "INTERNAL"),
    ];
}

/// <summary>Reads the v1/v2 JSON shapes; tolerant to missing fields and to dates as epoch ms or ISO-8601.</summary>
internal static class DtJson
{
    public static string? Str(JsonNode? n, string key) =>
        n?[key] is JsonValue v ? v.GetValueKind() switch
        {
            JsonValueKind.String => v.GetValue<string>(),
            JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => v.ToJsonString(),
            _ => null,
        } : null;

    public static bool Bool(JsonNode? n, string key, bool fallback = false) =>
        n?[key] is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? v.GetValue<bool>() : fallback;

    public static bool? BoolOrNull(JsonNode? n, string key) =>
        n?[key] is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? v.GetValue<bool>() : null;

    public static double? Num(JsonNode? n, string key) =>
        n?[key] is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? v.GetValue<double>()
        : n?[key] is JsonValue s && s.GetValueKind() == JsonValueKind.String && double.TryParse(s.GetValue<string>(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    public static long Long(JsonNode? n, string key) => (long)(Num(n, key) ?? 0);

    public static DateTimeOffset? Date(JsonNode? n, string key)
    {
        if (n?[key] is not JsonValue v)
        {
            return null;
        }

        if (v.GetValueKind() == JsonValueKind.Number)
        {
            return DateTimeOffset.FromUnixTimeMilliseconds((long)v.GetValue<double>());
        }

        return v.GetValueKind() == JsonValueKind.String && DateTimeOffset.TryParse(v.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;
    }

    public static IEnumerable<JsonNode> Items(JsonNode? n) =>
        (n is JsonArray a ? a : n?["items"] as JsonArray ?? []).OfType<JsonNode>();

    public static DtProject Project(JsonNode p)
    {
        var parent = p["parent"];
        var metrics = p["metrics"];
        return new DtProject(
            Str(p, "uuid") ?? "",
            Str(p, "name") ?? "",
            Str(p, "version"),
            Str(parent, "uuid") ?? Str(p, "parent_uuid"),
            BoolOrNull(p, "active") ?? (Str(p, "state") is { } st ? st == "ACTIVE" : true),
            BoolOrNull(p, "hasChildren") ?? Bool(p, "has_children"),
            Date(p, "lastBomImport") ?? Date(p, "last_bom_import"),
            p["tags"] is JsonArray tags ? tags.Select(t => t is JsonObject o ? Str(o, "name") : t?.GetValueKind() == JsonValueKind.String ? t.GetValue<string>() : null).OfType<string>().ToList() : [],
            metrics is null ? null : new SeverityCounts(Long(metrics, "critical"), Long(metrics, "high"), Long(metrics, "medium"), Long(metrics, "low"), Long(metrics, "unassigned")),
            BoolOrNull(p, "isLatest") ?? BoolOrNull(p, "is_latest"),
            Str(parent, "name"),
            Str(parent, "version"));
    }

    public static DtComponent Component(JsonNode? c) =>
        new(Str(c, "uuid") ?? "", Str(c, "name") ?? "", Str(c, "group"), Str(c, "version"), Str(c, "purl"));

    public static DtVulnerability Vulnerability(JsonNode v) => new()
    {
        Uuid = Str(v, "uuid") ?? "",
        Source = Str(v, "source") ?? "",
        VulnId = Str(v, "vulnId") ?? "",
        Title = Str(v, "title"),
        Description = Str(v, "description"),
        Detail = Str(v, "detail"),
        Recommendation = Str(v, "recommendation"),
        References = Str(v, "references"),
        Severity = Str(v, "severity"),
        CvssV3Score = Num(v, "cvssV3BaseScore"),
        CvssV3Vector = Str(v, "cvssV3Vector"),
        CvssV4Score = Num(v, "cvssV4Score"),
        CvssV4Vector = Str(v, "cvssV4Vector"),
        EpssScore = Num(v, "epssScore"),
        EpssPercentile = Num(v, "epssPercentile"),
        IsKev = BoolOrNull(v, "isKev"),
        Published = Date(v, "published"),
        Updated = Date(v, "updated"),
        Cwes = v["cwes"] is JsonArray cwes
            ? cwes.Select(c => c is JsonObject o ? (Str(o, "cweId") is { } id ? "CWE-" + id + (Str(o, "name") is { } n ? " " + n : "") : null) : c?.ToJsonString() is { } raw ? "CWE-" + raw : null).OfType<string>().ToList()
            : [],
        Aliases = Aliases(v["aliases"]),
        VulnerableVersions = Str(v, "vulnerableVersions"),
        PatchedVersions = Str(v, "patchedVersions"),
    };

    public static IReadOnlyList<DtAlias> Aliases(JsonNode? n)
    {
        if (n is not JsonArray arr)
        {
            return [];
        }

        var result = new List<DtAlias>();
        foreach (var a in arr)
        {
            foreach (var (field, source) in VulnSources.AliasFields)
            {
                if (Str(a, field) is { Length: > 0 } id && !result.Any(r => r.Source == source && r.VulnId.Equals(id, StringComparison.OrdinalIgnoreCase)))
                {
                    result.Add(new DtAlias(source, id));
                }
            }
        }

        return result;
    }

    public static DtFinding Finding(JsonNode f, string projectUuid)
    {
        var a = f["analysis"];
        return new DtFinding(
            Str(f["component"], "project") ?? projectUuid,
            Component(f["component"]),
            Vulnerability(f["vulnerability"] ?? new JsonObject()),
            new DtFindingAnalysis(Str(a, "state") ?? Str(a, "analysisState"), Bool(a, "isSuppressed"), Str(a, "detail")));
    }

    public static DtAnalysis Analysis(JsonNode a) => new(
        Str(a, "analysisState") ?? AnalysisValues.NotSet,
        NullIfNotSet(Str(a, "analysisJustification")),
        NullIfNotSet(Str(a, "analysisResponse")),
        Str(a, "analysisDetails"),
        Bool(a, "isSuppressed"),
        a["analysisComments"] is JsonArray comments
            ? comments.Select(c => new DtComment(Date(c, "timestamp"), Str(c, "commenter"), Str(c, "comment") ?? "")).ToList()
            : []);

    public static DtViolation Violation(JsonNode v)
    {
        var condition = v["policyCondition"];
        var policy = condition?["policy"];
        var a = v["analysis"];
        var conditionText = condition is null ? null
            : string.Join(" ", new[] { Str(condition, "subject"), Str(condition, "operator"), Str(condition, "value") }.Where(s => !string.IsNullOrEmpty(s)));
        return new DtViolation(
            Str(v, "uuid") ?? "",
            Str(v, "type") ?? "",
            Str(policy, "violationState"),
            v["component"] is null ? null : Component(v["component"]),
            Str(policy, "name"),
            string.IsNullOrWhiteSpace(conditionText) ? null : conditionText,
            Str(a, "analysisState"),
            Bool(a, "isSuppressed"),
            Date(v, "timestamp"),
            Str(v, "text"));
    }

    private static string? NullIfNotSet(string? s) => s is null or AnalysisValues.NotSet ? null : s;
}
