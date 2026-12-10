using DTrackMcp.Core.DTrack;

namespace DTrackMcp.Core.Tools;

/// <summary>A vulnerability as the AI named it, with every ID it is known under on this instance.</summary>
/// <param name="Vulnerability">Null when the instance does not know the ID in any source.</param>
/// <param name="Ids">The given ID first, then the aliases (when wanted).</param>
internal sealed record VulnRef(string Requested, DtVulnerability? Vulnerability, IReadOnlyList<DtAlias> Ids)
{
    public string Display => Vulnerability is { } v ? v.VulnId : Requested;

    /// <summary>True when the finding's vulnerability is this one, under its own ID or an alias.</summary>
    public bool Matches(DtVulnerability v)
    {
        if (Vulnerability is { Uuid.Length: > 0 } me && me.Uuid.Equals(v.Uuid, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        bool Known(string id) => Ids.Any(i => i.VulnId.Equals(id, StringComparison.OrdinalIgnoreCase));
        return Known(v.VulnId) || v.Aliases.Any(a => Known(a.VulnId));
    }

    /// <summary>Which of the IDs a finding was found under ("GHSA-…" when the CVE was asked).</summary>
    public string FoundAs(DtVulnerability v) =>
        Ids.FirstOrDefault(i => i.VulnId.Equals(v.VulnId, StringComparison.OrdinalIgnoreCase))?.VulnId ?? v.VulnId;
}

internal static class VulnLookup
{
    /// <summary>Looks the ID up in the likely sources; adds the aliases the instance knows when <paramref name="withAliases"/>.</summary>
    public static async Task<VulnRef> ResolveAsync(IDTrackClient client, string id, bool withAliases, CancellationToken ct)
    {
        var candidates = VulnSources.Candidates(id);
        DtVulnerability? found = null;
        foreach (var (source, vulnId) in candidates)
        {
            found = await client.GetVulnerabilityAsync(source, vulnId, ct).ConfigureAwait(false);
            if (found is not null)
            {
                break;
            }
        }

        var ids = new List<DtAlias>();
        void Add(string source, string vulnId)
        {
            if (!ids.Any(i => i.Source.Equals(source, StringComparison.OrdinalIgnoreCase) && i.VulnId.Equals(vulnId, StringComparison.OrdinalIgnoreCase)))
            {
                ids.Add(new DtAlias(source, vulnId));
            }
        }

        if (found is not null)
        {
            Add(found.Source, found.VulnId);
            if (withAliases)
            {
                foreach (var a in found.Aliases.Where(a => a.Source != "GSD"))
                {
                    Add(a.Source, a.VulnId);
                }
            }
        }
        else
        {
            Add(candidates[0].Source, candidates[0].VulnId);
        }

        return new VulnRef(id.Trim(), found, ids);
    }

    /// <summary>
    /// Findings of this vulnerability in one project (suppressed ones included): one search per ID, because
    /// the search only matches a finding's own vulnerability ID, not its aliases.
    /// </summary>
    public static async Task<IReadOnlyList<DtFinding>> FindingsAsync(IDTrackClient client, string projectUuid, VulnRef vuln, CancellationToken ct)
    {
        var lists = await Task.WhenAll(vuln.Ids.Select(id => client.FindingsAsync(projectUuid, includeSuppressed: true, id.VulnId, ct))).ConfigureAwait(false);
        return lists.SelectMany(l => l).Where(f => vuln.Matches(f.Vulnerability))
            .GroupBy(f => f.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
    }
}
