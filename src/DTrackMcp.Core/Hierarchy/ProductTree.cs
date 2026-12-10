namespace DTrackMcp.Core.Hierarchy;

/// <summary>One Dependency-Track project as the hierarchy needs it.</summary>
/// <param name="ParentUuid">Parent project, null for a root.</param>
/// <param name="IsPlaceholder">A parent the API key cannot see: kept so the path is right; it has no rights of its own.</param>
public sealed record ProjectNode(
    string Uuid,
    string Name,
    string? Version,
    string? ParentUuid,
    bool Active = true,
    bool IsPlaceholder = false)
{
    /// <summary>Path element: name plus version ("Alpha 3.2"), or the name alone.</summary>
    public string Label => string.IsNullOrWhiteSpace(Version) ? Name : $"{Name} {Version}";

    public IReadOnlyList<string> Tags { get; init; } = [];

    public DateTimeOffset? LastBomImport { get; init; }

    /// <summary>Name and version of the parent as the project list reports them, also when the key cannot open the parent.</summary>
    public string? ParentName { get; init; }

    public string? ParentVersion { get; init; }
}

/// <summary>
/// The product hierarchy of one connection, rebuilt from the projects the API key can see:
/// nodes are parent projects, leaves hold the SBOM and the findings. Parents the key cannot see
/// become placeholders so every path is complete.
/// </summary>
public sealed class ProductTree
{
    public const string PathSeparator = " / ";

    private readonly Dictionary<string, ProjectNode> _byUuid;
    private readonly Dictionary<string, List<ProjectNode>> _children;

    public ProductTree(IEnumerable<ProjectNode> projects)
    {
        _byUuid = new(StringComparer.OrdinalIgnoreCase);
        foreach (var p in projects)
        {
            // A real project wins over a placeholder with the same UUID.
            if (!_byUuid.TryGetValue(p.Uuid, out var existing) || existing.IsPlaceholder)
            {
                _byUuid[p.Uuid] = p;
            }
        }

        foreach (var p in _byUuid.Values.ToList())
        {
            if (p.ParentUuid is { } parent && !_byUuid.ContainsKey(parent))
            {
                _byUuid[parent] = new ProjectNode(parent, p.ParentName ?? "(not visible)", p.ParentName is null ? null : p.ParentVersion, null, IsPlaceholder: true);
            }
        }

        _children = new(StringComparer.OrdinalIgnoreCase);
        foreach (var p in _byUuid.Values)
        {
            if (p.ParentUuid is { } parent && !WouldCycle(p))
            {
                (_children.TryGetValue(parent, out var list) ? list : _children[parent] = []).Add(p);
            }
        }

        foreach (var list in _children.Values)
        {
            list.Sort(Compare);
        }

        Roots = _byUuid.Values.Where(p => p.ParentUuid is null || !_byUuid.ContainsKey(p.ParentUuid) || WouldCycle(p)).Order(Comparer<ProjectNode>.Create(Compare)).ToList();
    }

    public static ProductTree Empty { get; } = new([]);

    public IReadOnlyList<ProjectNode> Roots { get; }

    public IEnumerable<ProjectNode> All => _byUuid.Values;

    public int Count => _byUuid.Count;

    public ProjectNode? Find(string uuid) => _byUuid.GetValueOrDefault(uuid);

    public IReadOnlyList<ProjectNode> ChildrenOf(string uuid) => _children.TryGetValue(uuid, out var l) ? l : [];

    public bool IsLeaf(ProjectNode node) => !node.IsPlaceholder && ChildrenOf(node.Uuid).Count == 0;

    /// <summary>The node and its ancestors, the node first.</summary>
    public IReadOnlyList<ProjectNode> Chain(string uuid)
    {
        var chain = new List<ProjectNode>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var n = Find(uuid); n is not null && seen.Add(n.Uuid); n = n.ParentUuid is null ? null : Find(n.ParentUuid))
        {
            chain.Add(n);
        }

        return chain;
    }

    /// <summary>"Atlas / Alpha / Alpha 3.2".</summary>
    public string PathOf(string uuid)
    {
        var chain = Chain(uuid);
        return chain.Count == 0 ? uuid : string.Join(PathSeparator, chain.AsEnumerable().Reverse().Select(n => n.Label));
    }

    /// <summary>All leaves under a node (the node itself when it is a leaf), in tree order.</summary>
    public IReadOnlyList<ProjectNode> LeavesUnder(string uuid)
    {
        var result = new List<ProjectNode>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Walk(ProjectNode n)
        {
            if (!seen.Add(n.Uuid))
            {
                return;
            }

            if (IsLeaf(n))
            {
                result.Add(n);
                return;
            }

            foreach (var c in ChildrenOf(n.Uuid))
            {
                Walk(c);
            }
        }

        if (Find(uuid) is { } start)
        {
            Walk(start);
        }

        return result;
    }

    public IReadOnlyList<ProjectNode> Leaves() => _byUuid.Values.Where(IsLeaf).Order(Comparer<ProjectNode>.Create(Compare)).ToList();

    /// <summary>
    /// Finds projects by a reference the AI gives: a UUID, a path ("Alpha / Alpha 3.2", a trailing part is
    /// enough), "name version" or a name. Exact matches first; an ambiguous reference returns all candidates.
    /// </summary>
    public IReadOnlyList<ProjectNode> Match(string reference)
    {
        var r = reference.Trim();
        if (Find(r) is { } byId)
        {
            return [byId];
        }

        var real = _byUuid.Values.Where(n => !n.IsPlaceholder).ToList();
        var parts = r.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length > 1)
        {
            return real.Where(n => EndsWithPath(n.Uuid, parts)).ToList();
        }

        var byLabel = real.Where(n => n.Label.Equals(r, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byLabel.Count > 0)
        {
            return byLabel;
        }

        return real.Where(n => n.Name.Equals(r, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>All versions of one product: projects with the same name, newest version first.</summary>
    public IReadOnlyList<ProjectNode> VersionsOf(string name) =>
        _byUuid.Values.Where(n => !n.IsPlaceholder && n.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(n => n.Version, VersionComparer.Instance).ToList();

    private bool EndsWithPath(string uuid, string[] parts)
    {
        var chain = Chain(uuid);
        if (chain.Count < parts.Length)
        {
            return false;
        }

        for (var i = 0; i < parts.Length; i++)
        {
            var node = chain[i];
            var part = parts[parts.Length - 1 - i];
            if (!node.Label.Equals(part, StringComparison.OrdinalIgnoreCase) && !node.Name.Equals(part, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private bool WouldCycle(ProjectNode p)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { p.Uuid };
        for (var parent = p.ParentUuid; parent is not null; parent = Find(parent)?.ParentUuid)
        {
            if (!seen.Add(parent))
            {
                return true;
            }
        }

        return false;
    }

    private static int Compare(ProjectNode a, ProjectNode b)
    {
        var c = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
        return c != 0 ? c : -VersionComparer.Instance.Compare(a.Version, b.Version);
    }
}

/// <summary>Compares version strings numerically where possible ("3.10" after "3.9"); null first.</summary>
public sealed class VersionComparer : IComparer<string?>
{
    public static readonly VersionComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (x is null || y is null)
        {
            return x is null ? (y is null ? 0 : -1) : 1;
        }

        var a = Split(x);
        var b = Split(y);
        for (var i = 0; i < Math.Max(a.Count, b.Count); i++)
        {
            // A trailing text part is a pre-release: "1.2-rc1" before "1.2", "1.2.1" after it.
            if (i >= a.Count)
            {
                return long.TryParse(b[i], out _) ? -1 : 1;
            }

            if (i >= b.Count)
            {
                return long.TryParse(a[i], out _) ? 1 : -1;
            }

            var na = long.TryParse(a[i], out var la);
            var nb = long.TryParse(b[i], out var lb);
            var c = na && nb ? la.CompareTo(lb) : na ? 1 : nb ? -1 : StringComparer.OrdinalIgnoreCase.Compare(a[i], b[i]);
            if (c != 0)
            {
                return c;
            }
        }

        return 0;
    }

    private static List<string> Split(string v)
    {
        var parts = new List<string>();
        var current = new System.Text.StringBuilder();
        bool? digit = null;
        foreach (var ch in v)
        {
            if (!char.IsLetterOrDigit(ch))
            {
                Flush();
                continue;
            }

            if (digit is not null && digit != char.IsDigit(ch))
            {
                Flush();
            }

            digit = char.IsDigit(ch);
            current.Append(ch);
        }

        Flush();
        return parts;

        void Flush()
        {
            if (current.Length > 0)
            {
                parts.Add(current.ToString());
                current.Clear();
            }

            digit = null;
        }
    }
}
