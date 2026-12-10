namespace DTrackMcp.Core.Connections;

/// <summary>Values of an effective right: yes, no, n/a (cannot be checked on this instance) or ? (not checked yet).</summary>
public static class RightValue
{
    public const string Yes = "yes";
    public const string No = "no";
    public const string NotApplicable = "n/a";
    public const string Unknown = "?";
}

/// <summary>The Dependency-Track permissions the server cares about.</summary>
public static class DtPermissions
{
    public const string ViewPortfolio = "VIEW_PORTFOLIO";
    public const string ViewVulnerability = "VIEW_VULNERABILITY";
    public const string ViewPolicyViolation = "VIEW_POLICY_VIOLATION";
    public const string VulnerabilityAnalysis = "VULNERABILITY_ANALYSIS";
    public const string VulnerabilityAnalysisUpdate = "VULNERABILITY_ANALYSIS_UPDATE";
    public const string PortfolioManagement = "PORTFOLIO_MANAGEMENT";
    public const string AccessManagement = "ACCESS_MANAGEMENT";

    /// <summary>The four rights shown per project, in display order.</summary>
    public static readonly IReadOnlyList<string> Shown = [ViewPortfolio, ViewVulnerability, ViewPolicyViolation, VulnerabilityAnalysisUpdate];

    /// <summary>
    /// The right a tool group needs besides <see cref="ViewPortfolio"/>. Writing accepts the fine-grained
    /// VULNERABILITY_ANALYSIS_UPDATE or the coarse VULNERABILITY_ANALYSIS.
    /// </summary>
    public static string? RequiredFor(ToolGroup group) => group switch
    {
        ToolGroup.Search or ToolGroup.Findings or ToolGroup.TriageRead => ViewVulnerability,
        ToolGroup.Policies => ViewPolicyViolation,
        ToolGroup.TriageWrite => VulnerabilityAnalysisUpdate,
        _ => null,
    };
}

/// <summary>
/// Permissions of the connection's API key as found by the last connection test. Dependency-Track grants
/// them per team, so they hold for every project the key can see; which projects that is decides
/// portfolio access control.
/// </summary>
public sealed record KeyRights(IReadOnlyList<string> Permissions, DateTimeOffset CheckedAt)
{
    /// <summary>yes / no for one permission; the coarse VULNERABILITY_ANALYSIS counts for the _UPDATE right.</summary>
    public string Value(string permission)
    {
        bool Has(string p) => Permissions.Contains(p, StringComparer.OrdinalIgnoreCase);
        if (Has(permission))
        {
            return RightValue.Yes;
        }

        if (permission == DtPermissions.VulnerabilityAnalysisUpdate && Has(DtPermissions.VulnerabilityAnalysis))
        {
            return RightValue.Yes;
        }

        return RightValue.No;
    }

    /// <summary>True when the key has the coarse right only (allowed, but not the recommendation).</summary>
    public bool WritesWithCoarseRight =>
        Value(DtPermissions.VulnerabilityAnalysisUpdate) == RightValue.Yes
        && !Permissions.Contains(DtPermissions.VulnerabilityAnalysisUpdate, StringComparer.OrdinalIgnoreCase);
}
