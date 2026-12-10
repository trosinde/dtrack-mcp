using DTrackMcp.Core.DTrack;

namespace DTrackMcp.Tests;

/// <summary>
/// In-memory Dependency-Track behind <see cref="IDTrackClient"/> and <see cref="IDTrackWriter"/>: the sample
/// portfolio of the simulator (Atlas / Alpha 3.0, 3.1, 3.2 · Atlas / Beta 1.0 · Nova / Gamma 2.0 ·
/// Lab Secret 1.0), visibility per key, and every request recorded so tests can check the data load.
/// </summary>
internal sealed class FakeDTrack(ServerCapabilities capabilities) : IDTrackClient, IDTrackWriter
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
    public const string Log4j44832 = "CVE-2021-44832";
    public const string Jackson = "CVE-2022-42003";
    public const string LodashGhsa = "GHSA-p6mc-m468-83gw";
    public const string LodashCve = "CVE-2020-8203";

    public static readonly string[] AllRights = ["VIEW_PORTFOLIO", "VIEW_VULNERABILITY", "VIEW_POLICY_VIOLATION", "VULNERABILITY_ANALYSIS_UPDATE"];

    private long _clock = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    public ServerCapabilities Capabilities { get; } = capabilities;

    public List<DtProject> Projects { get; } = [];

    /// <summary>Component → its project.</summary>
    public List<(string Project, DtComponent Component)> Components { get; } = [];

    public List<DtVulnerability> Vulns { get; } = [];

    /// <summary>Which vulnerability affects which component (name@version).</summary>
    public List<(string VulnId, string Affects)> Affects { get; } = [];

    public List<(string Project, DtViolation Violation)> Violations { get; } = [];

    /// <summary>"component|vulnerability" → analysis.</summary>
    public Dictionary<string, DtAnalysis> Analyses { get; } = [];

    /// <summary>Projects the key cannot see; null = all visible.</summary>
    public HashSet<string>? Visible { get; set; }

    public List<string> Permissions { get; set; } = [.. AllRights];

    /// <summary>Every call: "projects", "vuln NVD:CVE-…", "findings &lt;uuid&gt;", "analysis …" …</summary>
    public List<string> Calls { get; } = [];

    public List<AnalysisUpdate> Writes { get; } = [];

    /// <summary>Makes every write fail like a key without VULNERABILITY_ANALYSIS_UPDATE.</summary>
    public bool RefuseWrites { get; set; }

    public static FakeDTrack Sample(string version = "5.2.3")
    {
        var d = new FakeDTrack(ServerCapabilities.From(version));
        DateTimeOffset T(int day) => new(2026, 11, day, 8, 0, 0, TimeSpan.Zero);
        DtProject P(string uuid, string name, string? version, string? parent, bool active = true, DateTimeOffset? bom = null, string[]? tags = null, bool latest = false) =>
            new(uuid, name, version, parent, active, false, bom, tags ?? [], null, latest);
        d.Projects.AddRange(
        [
            P(Atlas, "Atlas", null, null),
            P(Alpha, "Alpha", null, Atlas),
            P(Alpha30, "Alpha", "3.0", Alpha, active: false, bom: T(1)),
            P(Alpha31, "Alpha", "3.1", Alpha, bom: T(10), tags: ["release"]),
            P(Alpha32, "Alpha", "3.2", Alpha, bom: T(20), tags: ["release"], latest: true),
            P(Beta, "Beta", null, Atlas),
            P(Beta10, "Beta", "1.0", Beta, bom: T(5)),
            P(Nova, "Nova", null, null),
            P(Gamma20, "Gamma", "2.0", Nova, bom: T(15), latest: true),
            P(Secret, "Lab Secret", "1.0", null, bom: T(3)),
        ]);
        for (var i = 0; i < d.Projects.Count; i++)
        {
            var p = d.Projects[i];
            d.Projects[i] = p with { HasChildren = d.Projects.Any(c => c.ParentUuid == p.Uuid) };
        }

        d.Comp(Alpha30, "000001", "org.apache.logging.log4j", "log4j-core", "2.14.1", "maven");
        d.Comp(Alpha31, "000001", "org.apache.logging.log4j", "log4j-core", "2.14.1", "maven");
        d.Comp(Alpha32, "000001", "org.apache.logging.log4j", "log4j-core", "2.17.1", "maven");
        d.Comp(Alpha32, "000002", "com.fasterxml.jackson.core", "jackson-databind", "2.13.0", "maven");
        d.Comp(Beta10, "000003", null, "lodash", "4.17.15", "npm");
        d.Comp(Gamma20, "000002", "com.fasterxml.jackson.core", "jackson-databind", "2.13.0", "maven");
        d.Comp(Secret, "000001", "org.apache.logging.log4j", "log4j-core", "2.14.1", "maven");

        d.Vuln("2a000000-0000-4000-8000-000000000001", "NVD", Log4Shell, "CRITICAL", 10.0, 0.97, "Log4Shell", [new("GITHUB", "GHSA-jfh8-c2jp-5v3q")], "log4j-core@2.14.1");
        d.Vuln("2a000000-0000-4000-8000-000000000002", "NVD", Log4j44832, "MEDIUM", 6.6, 0.02, "Log4j JDBC appender RCE", [new("GITHUB", "GHSA-8489-44mv-ggj8")], "log4j-core@2.14.1", "log4j-core@2.17.1");
        d.Vuln("2a000000-0000-4000-8000-000000000003", "NVD", Jackson, "HIGH", 7.5, 0.01, "jackson-databind deep wrapper array nesting", [], "jackson-databind@2.13.0");
        d.Vuln("2a000000-0000-4000-8000-000000000004", "GITHUB", LodashGhsa, "HIGH", 7.4, 0.05, "Prototype pollution in lodash", [new("NVD", LodashCve)], "lodash@4.17.15");

        d.SetAnalysis(Alpha31, "log4j-core", Log4j44832, new DtAnalysis("NOT_AFFECTED", "CODE_NOT_REACHABLE", null, "JDBC appender is not configured.", false,
            [new DtComment(T(12), "Max Muster", "Analysis: NOT_SET → NOT_AFFECTED")]));
        d.SetAnalysis(Alpha30, "log4j-core", Log4j44832, new DtAnalysis("EXPLOITABLE", null, null, null, false, []));
        d.SetAnalysis(Alpha32, "log4j-core", Log4j44832, new DtAnalysis("IN_TRIAGE", null, null, null, false, []));

        d.Violations.Add((Alpha31, new DtViolation("3b000000-0000-4000-8000-000000000001", "SECURITY", "FAIL", d.Component(Alpha31, "log4j-core"), "No critical vulnerabilities", "SEVERITY IS CRITICAL", null, false, T(20), null)));
        d.Violations.Add((Alpha32, new DtViolation("3b000000-0000-4000-8000-000000000002", "LICENSE", "WARN", d.Component(Alpha32, "jackson-databind"), "Approved licenses", "LICENSE_GROUP IS_NOT Permissive", null, false, T(20), null)));
        return d;
    }

    public DtComponent Component(string project, string name) => Components.First(c => c.Project == project && c.Component.Name == name).Component;

    public DtVulnerability VulnById(string id) => Vulns.First(v => v.VulnId.Equals(id, StringComparison.OrdinalIgnoreCase));

    public DtAnalysis AnalysisOf(string project, string component, string vulnId) =>
        Analyses.GetValueOrDefault(Component(project, component).Uuid + "|" + VulnById(vulnId).Uuid) ?? DtAnalysis.None;

    public void SetAnalysis(string project, string component, string vulnId, DtAnalysis analysis) =>
        Analyses[Component(project, component).Uuid + "|" + VulnById(vulnId).Uuid] = analysis;

    /// <summary>Someone changes the analysis in Dependency-Track (a new comment): the stamp changes.</summary>
    public void Touch(string project, string component, string vulnId)
    {
        var a = AnalysisOf(project, component, vulnId);
        SetAnalysis(project, component, vulnId, a with { Comments = [.. a.Comments, new DtComment(DateTimeOffset.FromUnixTimeMilliseconds(++_clock), "Max Muster", "Edited in Dependency-Track.")] });
    }

    private void Comp(string project, string id, string? group, string name, string version, string purlType)
    {
        var purl = $"pkg:{purlType}/{(group is null ? "" : group + "/")}{name}@{version}";
        Components.Add((project, new DtComponent($"1c{id}-0000-4000-8000-{project[^12..]}", name, group, version, purl)));
    }

    private void Vuln(string uuid, string source, string id, string severity, double cvss, double epss, string title, DtAlias[] aliases, params string[] affects)
    {
        Vulns.Add(new DtVulnerability
        {
            Uuid = uuid,
            Source = source,
            VulnId = id,
            Severity = severity,
            CvssV3Score = cvss,
            EpssScore = epss,
            Title = title,
            Description = "Placeholder description of " + id + ".",
            Aliases = aliases,
        });
        foreach (var a in affects)
        {
            Affects.Add((id, a));
        }
    }

    private bool Sees(string project) => Visible is null || Visible.Contains(project);

    private IEnumerable<DtVulnerability> VulnsOf(DtComponent c) =>
        Vulns.Where(v => Affects.Contains((v.VulnId, $"{c.Name}@{c.Version}")));

    private void Need(string permission)
    {
        if (!Permissions.Contains(permission))
        {
            throw new DTrackApiException(DTrackErrorKind.Forbidden, $"403 – the API key needs {permission}.");
        }
    }

    public Task<IReadOnlyList<DtProject>> ListProjectsAsync(CancellationToken ct)
    {
        Calls.Add("projects");
        Need("VIEW_PORTFOLIO");
        return Task.FromResult<IReadOnlyList<DtProject>>(Projects.Where(p => Sees(p.Uuid)).ToList());
    }

    public Task<DtVulnerability?> GetVulnerabilityAsync(string source, string vulnId, CancellationToken ct)
    {
        Calls.Add($"vuln {source}:{vulnId}");
        Need("VIEW_VULNERABILITY");
        return Task.FromResult(Vulns.FirstOrDefault(v => v.Source == source && v.VulnId.Equals(vulnId, StringComparison.OrdinalIgnoreCase)));
    }

    public Task<IReadOnlyList<DtAffectedProject>> AffectedProjectsAsync(string source, string vulnId, bool excludeInactive, CancellationToken ct)
    {
        Calls.Add($"affected {source}:{vulnId}");
        Need("VIEW_PORTFOLIO");
        var v = Vulns.FirstOrDefault(x => x.Source == source && x.VulnId.Equals(vulnId, StringComparison.OrdinalIgnoreCase));
        if (v is null)
        {
            return Task.FromResult<IReadOnlyList<DtAffectedProject>>([]);
        }

        var list = Components.Where(c => VulnsOf(c.Component).Contains(v)).GroupBy(c => c.Project)
            .Select(g => (Project: Projects.First(p => p.Uuid == g.Key), Comps: g.Select(c => c.Component.Uuid).ToList()))
            .Where(x => Sees(x.Project.Uuid) && (!excludeInactive || x.Project.Active))
            .Select(x => new DtAffectedProject(x.Project.Uuid, x.Project.Name, x.Project.Version, x.Project.Active, x.Comps))
            .ToList();
        return Task.FromResult<IReadOnlyList<DtAffectedProject>>(list);
    }

    public Task<IReadOnlyList<DtFinding>> FindingsAsync(string projectUuid, bool includeSuppressed, string? searchText, CancellationToken ct)
    {
        Calls.Add($"findings {projectUuid}" + (searchText is null ? "" : " " + searchText));
        Need("VIEW_VULNERABILITY");
        if (!Sees(projectUuid) || Projects.All(p => p.Uuid != projectUuid))
        {
            throw new DTrackApiException(DTrackErrorKind.NotFound, "404 – the project could not be found.");
        }

        var rows = new List<DtFinding>();
        foreach (var (project, c) in Components.Where(c => c.Project == projectUuid))
        {
            foreach (var v in VulnsOf(c))
            {
                var a = Analyses.GetValueOrDefault(c.Uuid + "|" + v.Uuid);
                if (a?.Suppressed == true && !includeSuppressed)
                {
                    continue;
                }

                if (searchText is { Length: > 0 } s && !v.VulnId.Contains(s, StringComparison.OrdinalIgnoreCase)
                    && !v.Aliases.Any(x => x.VulnId.Contains(s, StringComparison.OrdinalIgnoreCase)) && !c.Name.Contains(s, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                rows.Add(new DtFinding(project, c, v, new DtFindingAnalysis(a?.State ?? "NOT_SET", a?.Suppressed ?? false, a?.Details)));
            }
        }

        return Task.FromResult<IReadOnlyList<DtFinding>>(rows);
    }

    public Task<IReadOnlyList<DtComponentHit>> FindComponentsAsync(string? name, string? group, string? purlPrefix, CancellationToken ct)
    {
        Calls.Add($"components {name}|{group}|{purlPrefix}");
        Need("VIEW_PORTFOLIO");
        var hits = Components.Where(c => Sees(c.Project)
                && (name is null || c.Component.Name.Contains(name, StringComparison.OrdinalIgnoreCase))
                && (group is null || (c.Component.Group ?? "").Contains(group, StringComparison.OrdinalIgnoreCase))
                && (purlPrefix is null || (c.Component.Purl ?? "").StartsWith(purlPrefix, StringComparison.Ordinal)))
            .Select(c =>
            {
                var p = Projects.First(x => x.Uuid == c.Project);
                return new DtComponentHit(c.Component, p.Uuid, p.Name, p.Version);
            }).ToList();
        return Task.FromResult<IReadOnlyList<DtComponentHit>>(hits);
    }

    public Task<DtAnalysis> GetAnalysisAsync(string projectUuid, string componentUuid, string vulnerabilityUuid, CancellationToken ct)
    {
        Calls.Add($"analysis {projectUuid} {componentUuid} {vulnerabilityUuid}");
        Need("VIEW_VULNERABILITY");
        return Task.FromResult(Analyses.GetValueOrDefault(componentUuid + "|" + vulnerabilityUuid) ?? DtAnalysis.None);
    }

    public Task<IReadOnlyList<DtViolation>> ViolationsAsync(string projectUuid, bool includeSuppressed, CancellationToken ct)
    {
        Calls.Add($"violations {projectUuid}");
        Need("VIEW_POLICY_VIOLATION");
        return Task.FromResult<IReadOnlyList<DtViolation>>(Violations.Where(v => v.Project == projectUuid && (includeSuppressed || !v.Violation.Suppressed)).Select(v => v.Violation).ToList());
    }

    public Task<KeyIdentity> KeyIdentityAsync(CancellationToken ct)
    {
        Calls.Add("identity");
        return Task.FromResult(new KeyIdentity("team", "Security Team", Permissions));
    }

    public Task<DtAnalysis> SetAnalysisAsync(AnalysisUpdate u, CancellationToken ct)
    {
        Calls.Add($"PUT analysis {u.ProjectUuid} {u.ComponentUuid} {u.VulnerabilityUuid}");
        if (RefuseWrites || !Permissions.Contains("VULNERABILITY_ANALYSIS_UPDATE"))
        {
            throw new DTrackApiException(DTrackErrorKind.Forbidden, "403 – the API key needs VULNERABILITY_ANALYSIS_UPDATE.");
        }

        Writes.Add(u);
        var key = u.ComponentUuid + "|" + u.VulnerabilityUuid;
        var a = Analyses.GetValueOrDefault(key) ?? DtAnalysis.None;
        var comments = a.Comments.ToList();
        void Note(string text) => comments.Add(new DtComment(DateTimeOffset.FromUnixTimeMilliseconds(++_clock), "Security Team", text));
        if (u.State is { } s && s != a.State)
        {
            Note($"Analysis: {a.State} → {s}");
        }

        if (u.Comment is { Length: > 0 } c)
        {
            Note(c);
        }

        a = a with
        {
            State = u.State ?? a.State,
            Justification = u.Justification is null ? a.Justification : u.Justification == "NOT_SET" ? null : u.Justification,
            Response = u.Response is null ? a.Response : u.Response == "NOT_SET" ? null : u.Response,
            Details = u.Details ?? a.Details,
            Suppressed = u.Suppressed ?? a.Suppressed,
            Comments = comments,
        };
        Analyses[key] = a;
        return Task.FromResult(a);
    }
}
