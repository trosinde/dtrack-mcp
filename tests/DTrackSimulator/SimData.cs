namespace DTrackSimulator;

public sealed record SimProject(string Uuid, string Name, string? Version, string? Parent, bool Active = true, bool IsLatest = false, long? LastBomImport = null, string[]? Tags = null);

public sealed record SimComponent(string Uuid, string Project, string? Group, string Name, string Version, string Purl);

public sealed record SimVuln(string Uuid, string Source, string VulnId, string Severity, double Cvss, double Epss, string Title, string[] Aliases, string[] AffectsPurls);

public sealed record SimViolation(string Uuid, string Project, string Component, string Type, string Level, string Policy, string Condition);

public sealed class SimAnalysis
{
    public string State { get; set; } = "NOT_SET";

    public string? Justification { get; set; }

    public string? Response { get; set; }

    public string? Details { get; set; }

    public bool Suppressed { get; set; }

    public List<(long Time, string Commenter, string Text)> Comments { get; } = [];
}

/// <summary>
/// Sample portfolio: Atlas / Alpha (3.0, 3.1, 3.2), Atlas / Beta 1.0, Nova / Gamma 2.0, Lab Secret 1.0.
/// Log4Shell is listed as CVE-2021-44228 (NVD) in Alpha 3.0, 3.1 and Lab Secret and only as GHSA-jfh8-c2jp-5v3q (GITHUB) in Gamma 2.0.
/// </summary>
public sealed class SimData
{
    public const string Atlas = "0b000000-0000-4000-8000-000000000001";
    public const string Alpha = "0b000000-0000-4000-8000-000000000002";
    public const string Alpha30 = "0b000000-0000-4000-8000-000000000030";
    public const string Alpha31 = "0b000000-0000-4000-8000-000000000031";
    public const string Alpha32 = "0b000000-0000-4000-8000-000000000032";
    public const string Beta = "0b000000-0000-4000-8000-000000000003";
    public const string Beta10 = "0b000000-0000-4000-8000-000000000010";
    public const string Nova = "0c000000-0000-4000-8000-000000000001";
    public const string Gamma20 = "0c000000-0000-4000-8000-000000000020";
    public const string Secret = "0d000000-0000-4000-8000-000000000001";

    public const string Log4Shell = "CVE-2021-44228";
    public const string Log4ShellGhsa = "GHSA-jfh8-c2jp-5v3q";
    public const string Log4j44832 = "CVE-2021-44832";
    public const string Jackson = "CVE-2022-42003";
    public const string LodashGhsa = "GHSA-p6mc-m468-83gw";
    public const string LodashCve = "CVE-2020-8203";

    /// <summary>What the portfolio-access-control key sees: Alpha's leaves and Gamma 2.0, not their parents nor Lab Secret.</summary>
    public static readonly IReadOnlySet<string> PacVisible = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Alpha, Alpha30, Alpha31, Alpha32, Gamma20 };

    public List<SimProject> Projects { get; } = [];

    public List<SimComponent> Components { get; } = [];

    public List<SimVuln> Vulns { get; } = [];

    public List<SimViolation> Violations { get; } = [];

    /// <summary>"component|vuln" → analysis.</summary>
    public Dictionary<string, SimAnalysis> Analyses { get; } = [];

    public static SimData Sample(int bulkProjects = 0)
    {
        var d = new SimData();
        long T(int day) => new DateTimeOffset(2026, 11, day, 8, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        d.Projects.AddRange(
        [
            new(Atlas, "Atlas", null, null),
            new(Alpha, "Alpha", null, Atlas),
            new(Alpha30, "Alpha", "3.0", Alpha, Active: false, LastBomImport: T(1)),
            new(Alpha31, "Alpha", "3.1", Alpha, LastBomImport: T(10), Tags: ["release"]),
            new(Alpha32, "Alpha", "3.2", Alpha, IsLatest: true, LastBomImport: T(20), Tags: ["release"]),
            new(Beta, "Beta", null, Atlas),
            new(Beta10, "Beta", "1.0", Beta, LastBomImport: T(5)),
            new(Nova, "Nova", null, null),
            new(Gamma20, "Gamma", "2.0", Nova, IsLatest: true, LastBomImport: T(15)),
            new(Secret, "Lab Secret", "1.0", null, LastBomImport: T(3)),
        ]);

        void Comp(string project, string id, string? group, string name, string version, string purlType)
        {
            var purl = $"pkg:{purlType}/{(group is null ? "" : group + "/")}{name}@{version}";
            d.Components.Add(new SimComponent($"1c{id}-0000-4000-8000-{project[^12..]}", project, group, name, version, purl));
        }

        Comp(Alpha30, "000001", "org.apache.logging.log4j", "log4j-core", "2.14.1", "maven");
        Comp(Alpha31, "000001", "org.apache.logging.log4j", "log4j-core", "2.14.1", "maven");
        Comp(Alpha32, "000001", "org.apache.logging.log4j", "log4j-core", "2.17.1", "maven");
        Comp(Alpha32, "000002", "com.fasterxml.jackson.core", "jackson-databind", "2.13.0", "maven");
        Comp(Beta10, "000003", null, "lodash", "4.17.15", "npm");
        Comp(Gamma20, "000002", "com.fasterxml.jackson.core", "jackson-databind", "2.13.0", "maven");
        Comp(Gamma20, "000001", "org.apache.logging.log4j", "log4j-core", "2.14.0", "maven");
        Comp(Secret, "000001", "org.apache.logging.log4j", "log4j-core", "2.14.1", "maven");

        d.Vulns.AddRange(
        [
            new("2a000000-0000-4000-8000-000000000001", "NVD", Log4Shell, "CRITICAL", 10.0, 0.97, "Log4Shell", [Log4ShellGhsa], ["log4j-core@2.14.1"]),
            new("2a000000-0000-4000-8000-000000000002", "NVD", Log4j44832, "MEDIUM", 6.6, 0.02, "Log4j JDBC appender RCE", ["GHSA-8489-44mv-ggj8"], ["log4j-core@2.14.1", "log4j-core@2.17.1"]),
            new("2a000000-0000-4000-8000-000000000003", "NVD", Jackson, "HIGH", 7.5, 0.01, "jackson-databind deep wrapper array nesting", [], ["jackson-databind@2.13.0"]),
            // Log4Shell once more as GitHub advisory: Gamma's log4j 2.14.0 is only listed under the GHSA (alias tests).
            new("2a000000-0000-4000-8000-000000000005", "GITHUB", Log4ShellGhsa, "CRITICAL", 10.0, 0.97, "Remote code injection in Log4j", [Log4Shell], ["log4j-core@2.14.0"]),
            new("2a000000-0000-4000-8000-000000000004", "GITHUB", LodashGhsa, "HIGH", 7.4, 0.05, "Prototype pollution in lodash", [LodashCve], ["lodash@4.17.15"]),
        ]);

        var x31log = d.Component(Alpha31, "log4j-core")!;
        var a = d.Analysis(x31log.Uuid, d.Vuln(Log4j44832)!.Uuid);
        a.State = "NOT_AFFECTED";
        a.Justification = "CODE_NOT_REACHABLE";
        a.Details = "JDBC appender is not configured.";
        a.Comments.Add((T(12), "Max Muster", "Analysis: NOT_SET → NOT_AFFECTED"));
        var x30log = d.Component(Alpha30, "log4j-core")!;
        d.Analysis(x30log.Uuid, d.Vuln(Log4j44832)!.Uuid).State = "EXPLOITABLE";
        var x32log = d.Component(Alpha32, "log4j-core")!;
        d.Analysis(x32log.Uuid, d.Vuln(Log4j44832)!.Uuid).State = "IN_TRIAGE";

        d.Violations.Add(new("3b000000-0000-4000-8000-000000000001", Alpha31, x31log.Uuid, "SECURITY", "FAIL", "No critical vulnerabilities", "SEVERITY IS CRITICAL"));
        d.Violations.Add(new("3b000000-0000-4000-8000-000000000002", Alpha32, d.Component(Alpha32, "jackson-databind")!.Uuid, "LICENSE", "WARN", "Approved licenses", "LICENSE_GROUP IS_NOT Permissive"));

        if (bulkProjects > 0)
        {
            const string bulk = "0e000000-0000-4000-8000-000000000000";
            d.Projects.Add(new(bulk, "Bulk", null, null));
            for (var i = 1; i <= bulkProjects; i++)
            {
                d.Projects.Add(new($"0e000000-0000-4000-8000-{i:D12}", "Bulk", $"1.{i}", bulk));
            }
        }

        return d;
    }

    public SimProject? Project(string uuid) => Projects.FirstOrDefault(p => p.Uuid.Equals(uuid, StringComparison.OrdinalIgnoreCase));

    public SimComponent? Component(string project, string name) => Components.FirstOrDefault(c => c.Project == project && c.Name == name);

    public SimVuln? Vuln(string id) => Vulns.FirstOrDefault(v => v.VulnId.Equals(id, StringComparison.OrdinalIgnoreCase));

    public SimAnalysis Analysis(string component, string vuln)
    {
        var key = component + "|" + vuln;
        return Analyses.TryGetValue(key, out var a) ? a : Analyses[key] = new SimAnalysis();
    }

    /// <summary>Vulnerabilities that affect a component (by name@version).</summary>
    public IEnumerable<SimVuln> VulnsOf(SimComponent c) => Vulns.Where(v => v.AffectsPurls.Contains($"{c.Name}@{c.Version}"));
}
