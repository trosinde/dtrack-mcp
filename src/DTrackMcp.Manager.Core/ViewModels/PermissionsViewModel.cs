using System.Collections.ObjectModel;
using DTrackMcp.Core;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.Hierarchy;
using DTrackMcp.Core.Permissions;
using DTrackMcp.Core.Tools;
using DTrackMcp.Manager.Core.Mvvm;
using DTrackMcp.Manager.Core.Services;

namespace DTrackMcp.Manager.Core.ViewModels;

public enum PermissionLevel
{
    /// <summary>The defaults for every connection (group level).</summary>
    Defaults,
    Connection,

    /// <summary>A project in the product tree: node, leaf or placeholder.</summary>
    Project,
}

/// <summary>One mode cell: a group on one row. Clicking cycles inherited → Allowed → Ask → Blocked → inherited.</summary>
public sealed class PermissionCell : ObservableObject
{
    private readonly PermissionsViewModel _owner;

    internal PermissionCell(PermissionsViewModel owner, PermissionRow row, ToolGroup group)
    {
        _owner = owner;
        Row = row;
        Group = group;
        CycleCommand = new RelayCommand(Cycle);
        SetCommand = new RelayCommand(m => Own = Enum.TryParse<PermissionMode>(m as string, out var mode) ? mode : null);
    }

    public PermissionRow Row { get; }

    public ToolGroup Group { get; }

    public RelayCommand CycleCommand { get; }

    /// <summary>"Allowed", "Ask", "Blocked" or anything else (inherit).</summary>
    public RelayCommand SetCommand { get; }

    /// <summary>Mode set on exactly this row; null = inherited.</summary>
    public PermissionMode? Own
    {
        get => _owner.GetOwn(Row, Group);
        set => _owner.SetOwn(Row, Group, value);
    }

    /// <summary>Mode after the levels (without rights).</summary>
    public PermissionMode Mode => _owner.ResolveMode(Row, Group);

    /// <summary>Faded in the UI: the mode comes from a level above.</summary>
    public bool IsInherited => Own is null;

    public string Text => Mode.ToString();

    /// <summary>"g" Allowed, "y" Ask, "r" Blocked.</summary>
    public string Tone => Mode switch
    {
        PermissionMode.Allowed => "g",
        PermissionMode.Ask => "y",
        _ => "r",
    };

    /// <summary>Effective result with rights and visibility, e.g. "Blocked · no right"; null when it equals the mode.</summary>
    public string? Effective => _owner.EffectiveFor(Row, Group);

    public string Tooltip => _owner.TooltipFor(this);

    private void Cycle() => Own = Own switch
    {
        null => PermissionMode.Allowed,
        PermissionMode.Allowed => PermissionMode.Ask,
        PermissionMode.Ask => PermissionMode.Blocked,
        _ => null,
    };

    public void Refresh()
    {
        foreach (var n in new[] { nameof(Own), nameof(Mode), nameof(IsInherited), nameof(Text), nameof(Tone), nameof(Effective), nameof(Tooltip) })
        {
            OnPropertyChanged(n);
        }
    }
}

/// <summary>One row of the permission matrix: defaults, the connection, or a project of the product tree.</summary>
public sealed class PermissionRow : ObservableObject
{
    private readonly PermissionsViewModel _owner;
    private bool _isExpanded;

    internal PermissionRow(PermissionsViewModel owner, PermissionLevel level, string title, string? note, int depth, ProjectNode? project = null, bool isLeaf = false)
    {
        _owner = owner;
        Level = level;
        Title = title;
        Note = note;
        Depth = depth;
        Project = project;
        IsLeaf = isLeaf;
        Cells = PermissionsViewModel.Columns.Select(g => new PermissionCell(owner, this, g)).ToList();
        ToggleCommand = new RelayCommand(() => IsExpanded = !IsExpanded, () => HasChildren);
        HideCommand = new RelayCommand(() => IsHidden = !IsHidden, () => Project is { IsPlaceholder: false });
        ResetCommand = new RelayCommand(() => owner.Reset(this), () => HasOverride);
    }

    public PermissionLevel Level { get; }

    public string Title { get; }

    /// <summary>Text beside the title: "connection · 5.2.2", "4 releases", "not visible · placeholder".</summary>
    public string? Note { get; }

    public int Depth { get; }

    public double IndentWidth => Depth * 18;

    public ProjectNode? Project { get; }

    public string? Uuid => Project?.Uuid;

    public bool IsLeaf { get; }

    /// <summary>A parent the key cannot see: greyed, only passes settings down.</summary>
    public bool IsPlaceholder => Project?.IsPlaceholder == true;

    public IReadOnlyList<PermissionCell> Cells { get; }

    public List<PermissionRow> Children { get; } = [];

    public bool HasChildren => Children.Count > 0;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (Set(ref _isExpanded, value))
            {
                OnPropertyChanged(nameof(ExpanderGlyph));
                _owner.RebuildVisible();
            }
        }
    }

    public string ExpanderGlyph => !HasChildren ? "" : IsExpanded ? "▾" : "▸";

    public RelayCommand ToggleCommand { get; }

    /// <summary>Marks the project (and everything below it) not visible to the AI.</summary>
    public RelayCommand HideCommand { get; }

    public RelayCommand ResetCommand { get; }

    /// <summary>Hidden here or by a parent.</summary>
    public bool IsHidden
    {
        get => _owner.IsHidden(this);
        set => _owner.SetHidden(this, value);
    }

    public bool IsHiddenHere => Uuid is { } u && _owner.IsHiddenHere(u);

    public bool HasOverride => Level != PermissionLevel.Defaults && Cells.Any(c => c.Own is not null);

    /// <summary>"override" when this row sets a mode itself.</summary>
    public string? Badge => HasOverride && Level == PermissionLevel.Project ? "override" : null;

    /// <summary>Effective rights of the key: "read · write · policy", "n/a" for placeholders, "?" when not tested.</summary>
    public Pill? Rights => _owner.RightsFor(this);

    /// <summary>Green dot: leaf; release with assessed findings is not known here, so leaves are neutral.</summary>
    public bool ShowDot => IsLeaf;

    public void Refresh()
    {
        foreach (var c in Cells)
        {
            c.Refresh();
        }

        foreach (var n in new[] { nameof(IsHidden), nameof(IsHiddenHere), nameof(HasOverride), nameof(Badge), nameof(Rights) })
        {
            OnPropertyChanged(n);
        }

        ResetCommand.RaiseCanExecuteChanged();
    }
}

/// <summary>One tool of the global tool list (tool level): mode or inherited from its group.</summary>
public sealed class ToolPermissionRow : ObservableObject
{
    private readonly PermissionsViewModel _owner;

    internal ToolPermissionRow(PermissionsViewModel owner, ToolDefinition tool)
    {
        _owner = owner;
        Tool = tool;
        CycleCommand = new RelayCommand(() => Own = Own switch
        {
            null => PermissionMode.Allowed,
            PermissionMode.Allowed => PermissionMode.Ask,
            PermissionMode.Ask => PermissionMode.Blocked,
            _ => null,
        });
    }

    public ToolDefinition Tool { get; }

    public string Name => Tool.Name;

    public string GroupText => Tool.Group.Display();

    public RelayCommand CycleCommand { get; }

    public PermissionMode? Own
    {
        get => _owner.GetToolOwn(Tool.Name);
        set => _owner.SetToolOwn(Tool.Name, value);
    }

    public PermissionMode Mode => PermissionEvaluator.Resolve(_owner.Draft, Tool, null, null).Mode;

    public bool IsInherited => Own is null;

    public string Text => Mode.ToString();

    public string Tone => Mode switch
    {
        PermissionMode.Allowed => "g",
        PermissionMode.Ask => "y",
        _ => "r",
    };

    public void Refresh()
    {
        foreach (var n in new[] { nameof(Own), nameof(Mode), nameof(IsInherited), nameof(Text), nameof(Tone) })
        {
            OnPropertyChanged(n);
        }
    }
}

/// <summary>A change between the applied and the live product tree, shown before "Apply".</summary>
public sealed record HierarchyChangeRow(string Kind, string Text);

/// <summary>
/// Page "Tools &amp; permissions": group → tool → connection → product tree → release. One matrix per
/// connection: rows are the connection and the projects of its applied product tree, columns the tool
/// groups. The deepest level that is set applies; the effective result is the more restrictive of the
/// mode, the key's rights and visibility.
/// </summary>
public sealed class PermissionsViewModel : ObservableObject
{
    public const string Subtitle = "Levels: group → tool → connection → product tree → release. The deepest level that is set applies.";
    public const string Footnote = "Effective = the more restrictive of mode and effective rights. Triage write starts Blocked at the connection; set it to Ask on a product to allow assessments there. A greyed node is a parent the key cannot see; it only passes settings down.";

    /// <summary>The configurable groups (System is always allowed).</summary>
    public static readonly ToolGroup[] Columns = [ToolGroup.Search, ToolGroup.Findings, ToolGroup.Policies, ToolGroup.TriageRead, ToolGroup.TriageWrite];

    private readonly ManagerContext _ctx;
    private PermissionSettings _draft = new();
    private Dictionary<string, List<string>> _hidden = [];
    private IReadOnlyList<Connection> _connections = [];
    private readonly List<PermissionRow> _roots = [];
    private Connection? _selected;
    private ProductTree _tree = ProductTree.Empty;
    private bool _isDirty;
    private bool _loading;
    private bool _busy;
    private int _maxWriteFindings;
    private string? _scanText;

    public PermissionsViewModel(ManagerContext ctx)
    {
        _ctx = ctx;
        SaveCommand = new RelayCommand(() => Save(), () => IsDirty);
        RescanCommand = new AsyncCommand(RescanAsync, () => _selected is not null && !IsBusy, ex => _ctx.Dialogs.Error("Rescan", ex.Message));
        ApplyCommand = new RelayCommand(Apply, () => Changes.Count > 0);
        Tools = ToolCatalog.All.Where(t => t.Group != ToolGroup.System).Select(t => new ToolPermissionRow(this, t)).ToList();
        Reload();
    }

    internal PermissionSettings Draft => _draft;

    public ObservableCollection<PermissionRow> Rows { get; } = [];

    public IReadOnlyList<PermissionRow> Roots => _roots;

    public IReadOnlyList<ToolPermissionRow> Tools { get; }

    public IReadOnlyList<string> ColumnTitles { get; } = Columns.Select(c => c.Display()).ToList();

    public ObservableCollection<Connection> ConnectionList { get; } = [];

    public ObservableCollection<HierarchyChangeRow> Changes { get; } = [];

    public RelayCommand SaveCommand { get; }

    public AsyncCommand RescanCommand { get; }

    public RelayCommand ApplyCommand { get; }

    public string SubtitleText => Subtitle;

    public string FootnoteText => Footnote;

    public string AlwaysAllowedText => "System (" + string.Join(", ", ToolCatalog.All.Where(t => t.Group == ToolGroup.System).Select(t => t.Name)) + ") is always allowed.";

    public Connection? SelectedConnection
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                BuildRows();
                RescanCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsBusy
    {
        get => _busy;
        private set
        {
            if (Set(ref _busy, value))
            {
                RescanCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>"Applied 10 Dec 08:41 · 3 changes found" or "Not scanned yet".</summary>
    public string? ScanText { get => _scanText; private set => Set(ref _scanText, value); }

    /// <summary>"Max findings per job" (config.json MaxWriteFindings).</summary>
    public int MaxWriteFindings
    {
        get => _maxWriteFindings;
        set
        {
            var v = Math.Clamp(value, 1, 10_000);
            if (Set(ref _maxWriteFindings, v) && !_loading)
            {
                IsDirty = true;
            }
        }
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (Set(ref _isDirty, value))
            {
                SaveCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>Called when the page is shown, optionally for one connection (id).</summary>
    public Task ShowAsync(string? connectionId = null)
    {
        if (!IsDirty)
        {
            Reload();
        }

        if (connectionId is not null && _connections.FirstOrDefault(c => c.Id == connectionId) is { } c)
        {
            SelectedConnection = c;
        }

        return Task.CompletedTask;
    }

    public void Reload()
    {
        _loading = true;
        _draft = _ctx.SafePermissions();
        _connections = _ctx.SafeConnections();
        _hidden = _connections.ToDictionary(c => c.Id, c => c.HiddenProjects.ToList());
        MaxWriteFindings = _ctx.Settings.MaxWriteFindings;
        ConnectionList.Clear();
        foreach (var c in _connections)
        {
            ConnectionList.Add(c);
        }

        var keep = _selected is null ? null : _connections.FirstOrDefault(c => c.Id == _selected.Id);
        _selected = keep ?? _connections.FirstOrDefault(c => c.IsDefault) ?? _connections.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedConnection));
        _loading = false;
        BuildRows();
        IsDirty = false;
        foreach (var t in Tools)
        {
            t.Refresh();
        }
    }

    private void BuildRows()
    {
        var expanded = AllRows().Where(r => r.IsExpanded).Select(r => r.Uuid ?? r.Level.ToString()).ToHashSet();
        _roots.Clear();
        Changes.Clear();
        _roots.Add(new PermissionRow(this, PermissionLevel.Defaults, "All connections", "defaults", 0));
        if (_selected is { } c)
        {
            _tree = _ctx.Hierarchy.TreeOf(c.Id);
            var version = c.Detected?.Version is { } v ? " · " + v : "";
            var conn = new PermissionRow(this, PermissionLevel.Connection, c.Name, "connection" + version, 0) { IsExpanded = false };
            foreach (var root in _tree.Roots)
            {
                conn.Children.Add(Build(root, 1));
            }

            _roots.Add(conn);
            conn.IsExpanded = true;
            var applied = _ctx.Hierarchy.Applied(c.Id);
            var scan = _ctx.Hierarchy.LastScan(c.Id);
            foreach (var ch in scan?.Changes ?? [])
            {
                Changes.Add(new HierarchyChangeRow(ch.Kind.ToString().ToLowerInvariant(), ch.Kind switch
                {
                    HierarchyChangeKind.Moved => $"{ch.OldPath} → {ch.NewPath}",
                    HierarchyChangeKind.Removed => ch.OldPath ?? ch.Uuid,
                    _ => ch.NewPath ?? ch.Uuid,
                }));
            }

            ScanText = applied is null
                ? scan is null ? "Product tree not loaded yet – Rescan reads it from Dependency-Track." : "Product tree read, not applied yet."
                : $"Applied {applied.AppliedAt.ToLocalTime():d MMM HH:mm}" + (Changes.Count > 0 ? $" · {Changes.Count} change(s) found – Apply to use them" : "");
        }
        else
        {
            _tree = ProductTree.Empty;
            ScanText = "No connection configured.";
        }

        ApplyCommand.RaiseCanExecuteChanged();
        foreach (var r in AllRows().Where(r => r.Uuid is not null && expanded.Contains(r.Uuid)))
        {
            r.IsExpanded = true;
        }

        RebuildVisible();
    }

    private PermissionRow Build(ProjectNode node, int depth)
    {
        var children = _tree.ChildrenOf(node.Uuid);
        var leaf = _tree.IsLeaf(node);
        var note = node.IsPlaceholder ? "not visible · placeholder"
            : leaf ? (node.Active ? null : "inactive")
            : children.Count(_tree.IsLeaf) is var n and > 0 && children.All(_tree.IsLeaf) ? (n == 1 ? "1 release" : $"{n} releases") : null;
        var row = new PermissionRow(this, PermissionLevel.Project, node.Label, note, depth, node, leaf);
        foreach (var child in children)
        {
            row.Children.Add(Build(child, depth + 1));
        }

        return row;
    }

    public void RebuildVisible()
    {
        if (_loading)
        {
            return;
        }

        Rows.Clear();
        void Walk(PermissionRow r)
        {
            Rows.Add(r);
            if (r.IsExpanded)
            {
                foreach (var c in r.Children)
                {
                    Walk(c);
                }
            }
        }

        foreach (var r in _roots)
        {
            Walk(r);
        }
    }

    public IEnumerable<PermissionRow> AllRows()
    {
        var stack = new Stack<PermissionRow>(_roots);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            yield return n;
            foreach (var c in n.Children)
            {
                stack.Push(c);
            }
        }
    }

    /// <summary>Finds a row by project label or path (tests, deep links); null finds the connection row.</summary>
    public PermissionRow? Find(string? project) => project is null
        ? _roots.FirstOrDefault(r => r.Level == PermissionLevel.Connection)
        : AllRows().FirstOrDefault(r => r.Project is { } p && (r.Title.Equals(project, StringComparison.OrdinalIgnoreCase) || _tree.PathOf(p.Uuid).Equals(project, StringComparison.OrdinalIgnoreCase) || p.Uuid.Equals(project, StringComparison.OrdinalIgnoreCase)));

    public PermissionRow Defaults => _roots[0];

    private IReadOnlyList<string> ChainOf(PermissionRow r) => r.Project is { } p ? _tree.Chain(p.Uuid).Select(n => n.Uuid).ToList() : [];

    internal PermissionMode? GetOwn(PermissionRow r, ToolGroup g)
    {
        var slot = Slot(r, create: false);
        return slot is not null && slot.Groups.TryGetValue(g, out var m) ? m : null;
    }

    internal void SetOwn(PermissionRow r, ToolGroup g, PermissionMode? mode)
    {
        if (r.Level == PermissionLevel.Defaults && mode is null)
        {
            _draft.Groups.Remove(g);
        }
        else
        {
            var slot = Slot(r, create: true)!;
            if (mode is { } m)
            {
                slot.Groups[g] = m;
            }
            else
            {
                slot.Groups.Remove(g);
            }

            if (r.Level == PermissionLevel.Project && r.Project is { } p)
            {
                slot.Label = _tree.PathOf(p.Uuid);
            }
        }

        Changed();
    }

    internal PermissionMode? GetToolOwn(string tool) => _draft.Tools.TryGetValue(tool, out var m) ? m : null;

    internal void SetToolOwn(string tool, PermissionMode? mode)
    {
        if (mode is { } m)
        {
            _draft.Tools[tool] = m;
        }
        else
        {
            _draft.Tools.Remove(tool);
        }

        Changed();
    }

    internal void Reset(PermissionRow r)
    {
        foreach (var g in Columns)
        {
            Slot(r, create: false)?.Groups.Remove(g);
        }

        Changed();
    }

    internal PermissionMode ResolveMode(PermissionRow r, ToolGroup g) => r.Level switch
    {
        PermissionLevel.Defaults => PermissionEvaluator.ResolveGroup(_draft, g, null, null).Mode,
        PermissionLevel.Connection => PermissionEvaluator.ResolveGroup(_draft, g, _selected?.Id, null).Mode,
        _ => PermissionEvaluator.ResolveGroup(_draft, g, _selected?.Id, ChainOf(r)).Mode,
    };

    /// <summary>Effective result on project rows, when rights or visibility restrict the mode.</summary>
    internal string? EffectiveFor(PermissionRow r, ToolGroup g)
    {
        if (r.Level != PermissionLevel.Project || _selected is not { } c || r.Project is null)
        {
            return null;
        }

        var tool = ToolCatalog.All.First(t => t.Group == g);
        var d = PermissionEvaluator.Evaluate(tool, Preview(c), new ProjectScope(r.Project.Uuid, _tree.PathOf(r.Project.Uuid), ChainOf(r)), _draft);
        return d.Kind switch
        {
            PermissionBlockKind.NoRight => "Blocked · no right",
            PermissionBlockKind.NotVisible => "Blocked · not visible",
            _ => null,
        };
    }

    internal string TooltipFor(PermissionCell cell)
    {
        var where = cell.IsInherited ? "inherited from the level above" : "set here";
        return $"{cell.Group.Display()}: {cell.Mode} ({where}). Click: Allowed → Ask → Blocked → inherit."
            + (cell.Effective is { } e ? $" Effective: {e}." : "");
    }

    internal Pill? RightsFor(PermissionRow r)
    {
        if (r.Level == PermissionLevel.Defaults || _selected is not { } c)
        {
            return null;
        }

        if (r.IsPlaceholder)
        {
            return new Pill("n/a", null, "A parent the key cannot see – only passes settings down");
        }

        if (r.Project is { } p && IsHidden(r))
        {
            return new Pill("hidden", StatusLevel.Error, "Marked not visible – tools answer “no access”");
        }

        if (c.Rights is not { } rights)
        {
            return new Pill("?", null, "Not tested yet – run the connection test on the Connections page");
        }

        var parts = new List<string>();
        var missing = new List<string>();
        void Add(string permission, string word)
        {
            (rights.Value(permission) == RightValue.Yes ? parts : missing).Add(word);
        }

        Add(DtPermissions.ViewVulnerability, "read");
        Add(DtPermissions.VulnerabilityAnalysisUpdate, "write");
        Add(DtPermissions.ViewPolicyViolation, "policy");
        if (rights.Value(DtPermissions.ViewPortfolio) != RightValue.Yes)
        {
            return new Pill("no access", StatusLevel.Error, "The key lacks VIEW_PORTFOLIO");
        }

        var text = string.Join(" · ", parts) + (missing.Count > 0 ? " | " + string.Join(", ", missing.Select(m => m + ": no")) : "");
        return new Pill(text, missing.Count == 0 ? StatusLevel.Ok : StatusLevel.Warning, $"Permissions of the key, checked {rights.CheckedAt.ToLocalTime():g}");
    }

    internal bool IsHiddenHere(string uuid) =>
        _selected is { } c && _hidden.TryGetValue(c.Id, out var l) && l.Contains(uuid, StringComparer.OrdinalIgnoreCase);

    internal bool IsHidden(PermissionRow r) => r.Project is { } p && _tree.Chain(p.Uuid).Any(n => IsHiddenHere(n.Uuid));

    internal void SetHidden(PermissionRow r, bool hidden)
    {
        if (_selected is not { } c || r.Uuid is not { } uuid)
        {
            return;
        }

        var list = _hidden.TryGetValue(c.Id, out var l) ? l : _hidden[c.Id] = [];
        list.RemoveAll(u => u.Equals(uuid, StringComparison.OrdinalIgnoreCase));
        if (hidden)
        {
            list.Add(uuid);
        }

        Changed();
    }

    /// <summary>The connection with the draft's hidden projects, for evaluation.</summary>
    private Connection Preview(Connection c)
    {
        var clone = c.Clone();
        clone.HiddenProjects = _hidden.TryGetValue(c.Id, out var l) ? l.ToList() : [];
        return clone;
    }

    internal void Changed()
    {
        if (_loading)
        {
            return;
        }

        IsDirty = true;
        foreach (var r in AllRows())
        {
            r.Refresh();
        }

        foreach (var t in Tools)
        {
            t.Refresh();
        }
    }

    private async Task RescanAsync()
    {
        if (_selected is not { } c)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var (_, error) = await _ctx.Hierarchy.RescanAsync(c);
            if (error is not null)
            {
                _ctx.Dialogs.Error("Rescan", error);
                return;
            }

            if (_ctx.Hierarchy.Applied(c.Id) is null)
            {
                // First tree of this connection: nothing to compare, apply at once.
                _ctx.Hierarchy.Apply(c.Id);
            }

            BuildRows();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Apply()
    {
        if (_selected is { } c && _ctx.Hierarchy.Apply(c.Id))
        {
            BuildRows();
            _ctx.NotifyConfigurationChanged();
        }
    }

    public bool Save()
    {
        try
        {
            _ctx.Permissions.Save(_draft);
            foreach (var c in _connections)
            {
                var hidden = _hidden.TryGetValue(c.Id, out var l) ? l : [];
                if (!hidden.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(c.HiddenProjects))
                {
                    _ctx.Connections.Update(c.Id, x => x.HiddenProjects = hidden.ToList());
                }
            }

            if (_ctx.Settings.MaxWriteFindings != MaxWriteFindings)
            {
                var settings = _ctx.Settings with { MaxWriteFindings = MaxWriteFindings };
                settings.Save(_ctx.Paths);
                _ctx.Settings = settings;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException or ConfigurationException)
        {
            _ctx.Dialogs.Error("Saving failed", ex.Message);
            return false;
        }

        IsDirty = false;
        _ctx.NotifyConfigurationChanged();
        Reload();
        return true;
    }

    public bool ConfirmLeave()
    {
        if (!IsDirty)
        {
            return true;
        }

        return _ctx.Dialogs.AskSaveChanges("Save changed permissions?") switch
        {
            true => Save(),
            false => Discard(),
            null => false,
        };
    }

    private bool Discard()
    {
        Reload();
        return true;
    }

    private ScopeModes? Slot(PermissionRow r, bool create)
    {
        switch (r.Level)
        {
            case PermissionLevel.Project when _selected is { } c && r.Uuid is { } uuid:
                var key = PermissionSettings.ProjectKey(c.Id, uuid);
                return create ? _draft.ForProject(c.Id, uuid) : _draft.Projects.GetValueOrDefault(key);
            case PermissionLevel.Connection when _selected is { } c:
                return create ? _draft.ForConnection(c.Id) : _draft.Connections.GetValueOrDefault(c.Id);
            case PermissionLevel.Defaults:
                return new ScopeModes { Groups = _draft.Groups, Tools = _draft.Tools };
            default:
                return null;
        }
    }
}
