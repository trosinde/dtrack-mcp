using System.Collections.ObjectModel;
using System.Globalization;
using DTrackMcp.Core;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.Hierarchy;
using DTrackMcp.Core.Permissions;
using DTrackMcp.Manager.Core.Mvvm;

namespace DTrackMcp.Manager.Core.ViewModels;

public enum WizardStepKind
{
    Connection,
    Products,
    Product,
    Summary,
}

/// <summary>One pill of the step indicator.</summary>
public sealed record WizardStepInfo(string Title, bool IsCurrent, bool IsDone);

/// <summary>An entry of the filter dropdown in step "Products": "All products (3)".</summary>
public sealed record WizardFilter(string Key, string Text)
{
    public override string ToString() => Text;
}

/// <summary>A right of the API key for one tool group: "yes" / "no" / "n/a" (placeholder) / "?" (not checked).</summary>
public sealed record GroupRight(ToolGroup Group, Pill Pill)
{
    public string Title => Group.Display();
}

/// <summary>Rights of the API key per tool group. Dependency-Track grants rights per key (team or service account), not per project.</summary>
public static class GroupRights
{
    /// <summary>The tool groups of the wizard, in column order.</summary>
    public static readonly IReadOnlyList<ToolGroup> Groups = [ToolGroup.Search, ToolGroup.Findings, ToolGroup.Policies, ToolGroup.TriageRead, ToolGroup.TriageWrite];

    /// <summary>True / false, or null when the rights were not read yet.</summary>
    public static bool? Has(KeyRights? rights, ToolGroup group)
    {
        if (rights is null)
        {
            return null;
        }

        var needed = DtPermissions.RequiredFor(group);
        return rights.Value(DtPermissions.ViewPortfolio) == RightValue.Yes
               && (needed is null || rights.Value(needed) == RightValue.Yes);
    }

    public static IReadOnlyList<GroupRight> Pills(KeyRights? rights, bool placeholder) =>
        Groups.Select(g => new GroupRight(g, placeholder
            ? new Pill("n/a", null, "Parent the API key cannot see – no rights of its own")
            : Has(rights, g) switch
            {
                true => new Pill("yes", StatusLevel.Ok),
                false => new Pill("no", StatusLevel.Error, "The API key lacks " + DtPermissions.RequiredFor(g)),
                null => new Pill("?", null, "Not checked yet"),
            })).ToList();
}

/// <summary>A row of step "Products": one top-level product of the product tree.</summary>
public sealed class DiscoveryRow : ObservableObject
{
    private bool _isSelected;

    public DiscoveryRow(ProjectNode node, int releases, KeyRights? rights, bool isConfigured)
    {
        Node = node;
        Releases = releases;
        IsConfigured = isConfigured;
        _isSelected = CanSelect;
        Rights = GroupRights.Pills(rights, node.IsPlaceholder);
    }

    public ProjectNode Node { get; }

    /// <summary>Project UUID.</summary>
    public string Key => Node.Uuid;

    /// <summary>"Atlas", or "(Atlas)" for a parent the key cannot see.</summary>
    public string Name => Node.IsPlaceholder && !Node.Label.StartsWith('(') ? $"({Node.Label})" : Node.Label;

    public int Releases { get; }

    /// <summary>"4 releases" or "not visible · placeholder".</summary>
    public string Detail => Node.IsPlaceholder ? "not visible · placeholder" : Releases == 1 ? "1 release" : $"{Releases} releases";

    public bool IsPlaceholder => Node.IsPlaceholder;

    /// <summary>Visible to the AI in the existing connection (not hidden).</summary>
    public bool IsConfigured { get; }

    public bool CanSelect => !IsConfigured && !IsPlaceholder;

    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value && CanSelect); }

    /// <summary>Search, Findings, Policies, Triage read, Triage write.</summary>
    public IReadOnlyList<GroupRight> Rights { get; }

    public Pill Status => IsConfigured ? new Pill("already set up", null) : new Pill("new", StatusLevel.Ok);
}

/// <summary>Mode of one tool group inside a product step.</summary>
public sealed class GroupModeChoice : ObservableObject
{
    private PermissionMode _mode;

    public GroupModeChoice(ToolGroup group, PermissionMode inherited, string? lockReason)
    {
        Group = group;
        Inherited = inherited;
        LockReason = lockReason;
        _mode = lockReason is null ? inherited : PermissionMode.Blocked;
    }

    public ToolGroup Group { get; }

    public string Title => Group.Display();

    /// <summary>The value the product would inherit; only differences are stored.</summary>
    public PermissionMode Inherited { get; }

    /// <summary>"key lacks VIEW_POLICY_VIOLATION" when the API key does not have the right.</summary>
    public string? LockReason { get; }

    public bool IsLocked => LockReason is not null;

    public bool IsEditable => !IsLocked;

    public PermissionMode Mode
    {
        get => _mode;
        set
        {
            if (!IsLocked && Set(ref _mode, value))
            {
                OnPropertyChanged(nameof(IsAllowed));
                OnPropertyChanged(nameof(IsAsk));
                OnPropertyChanged(nameof(IsBlocked));
                OnPropertyChanged(nameof(IsChanged));
            }
        }
    }

    public bool IsAllowed { get => Mode == PermissionMode.Allowed; set { if (value) { Mode = PermissionMode.Allowed; } } }

    public bool IsAsk { get => Mode == PermissionMode.Ask; set { if (value) { Mode = PermissionMode.Ask; } } }

    public bool IsBlocked { get => Mode == PermissionMode.Blocked; set { if (value) { Mode = PermissionMode.Blocked; } } }

    public bool IsChanged => !IsLocked && Mode != Inherited;
}

/// <summary>State of one "Product k of n" step. Dependency-Track addresses products by path, so there is no short name.</summary>
public sealed class ProductSetup : ObservableObject
{
    private readonly DiscoveryRow row;
    private readonly string path;
    private readonly IReadOnlyList<GroupModeChoice> groups;

    public ProductSetup(DiscoveryRow row, string path, IReadOnlyList<GroupModeChoice> groups)
    {
        this.row = row;
        this.path = path;
        this.groups = groups;
        foreach (var g in groups)
        {
            g.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(GroupModeChoice.Mode))
                {
                    OnPropertyChanged(nameof(ModesSummary));
                }
            };
        }
    }

    public DiscoveryRow Row => row;

    public string Key => row.Key;

    public string Name => row.Name;

    /// <summary>"Atlas" – the label stored with the modes in permissions.json.</summary>
    public string Path => path;

    public string Detail => row.Detail;

    public IReadOnlyList<GroupRight> Rights => row.Rights;

    public IReadOnlyList<GroupModeChoice> Groups => groups;

    public IReadOnlyDictionary<ToolGroup, PermissionMode> ChangedModes =>
        Groups.Where(g => g.IsChanged).ToDictionary(g => g.Group, g => g.Mode);

    public string ModesSummary
    {
        get
        {
            var changed = Groups.Where(g => g.IsChanged).Select(g => $"{g.Title}: {g.Mode}").ToList();
            return changed.Count == 0 ? "Default" : string.Join(" · ", changed);
        }
    }
}

/// <summary>
/// Setup wizard, like AzDO MCP's: Connection → Products (discovery table) → one step per selected product → Summary.
/// "Discover products" for an existing connection starts at "Products". Nothing is saved before "Apply".
/// </summary>
public sealed class SetupWizardViewModel : ObservableObject
{
    public const string FilterAll = "All products";
    public const string FilterNew = "New only";
    public const string FilterConfigured = "Already set up";
    public const string DefaultsHint = "Default for new products: read = Allowed · Triage write = Blocked.";
    public const string NextStepHint = "In the next step you go through each selected product and can set the mode per tool group. Products you leave unticked are hidden from the AI.";
    public const string RightsFootnote = "¹ Rights of this API key per tool group: green = yes · red = no (the tools of this group are blocked) · grey = n/a (placeholder, a parent the key cannot see). Search, Findings and Triage read need VIEW_VULNERABILITY, Policies VIEW_POLICY_VIOLATION, Triage write VULNERABILITY_ANALYSIS_UPDATE, all of them VIEW_PORTFOLIO. Dependency-Track grants them per team or service account, so they hold for every product the key can see.";
    public const string KeyHelp = "One API key for the whole server. Use the key of a team (or, from 5.2, a service account) with VIEW_PORTFOLIO, VIEW_VULNERABILITY and VIEW_POLICY_VIOLATION; for assessments also VULNERABILITY_ANALYSIS_UPDATE. Dependency-Track shows the key only once. Encrypted with Windows DPAPI.";

    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");

    private readonly ManagerContext _ctx;
    private Connection _connection = new();
    private bool _isNewConnection = true;
    private WizardStepKind _step = WizardStepKind.Connection;
    private int _productIndex;
    private ConnectionTestResult? _test;
    private DateTimeOffset _checkedAt;
    private bool _isBusy;
    private string? _message;
    private string _url = "";
    private string _name = "";
    private string _apiKey = "";
    private DateTime? _expires;
    private int _reminderDays = 7;
    private bool _allowHttp;
    private string _testText = "";
    private StatusLevel? _testLevel;
    private WizardFilter? _selectedFilter;

    public SetupWizardViewModel(ManagerContext ctx)
    {
        _ctx = ctx;
        TestCommand = new AsyncCommand(TestAsync, () => !IsBusy && IsConnectionStep, ex => FailTest(ex.Message));
        NextCommand = new RelayCommand(Next, () => CanGoNext);
        BackCommand = new RelayCommand(Back, () => CanGoBack);
        SkipRestCommand = new RelayCommand(SkipRest, () => Step == WizardStepKind.Product);
        ApplyCommand = new RelayCommand(Apply, () => Step == WizardStepKind.Summary && !IsBusy);
        CancelCommand = new RelayCommand(() => _ctx.Navigate("connections", _isNewConnection ? null : _connection.Id));
        SelectAllCommand = new RelayCommand(() =>
        {
            foreach (var r in Rows.Where(r => r.CanSelect))
            {
                r.IsSelected = true;
            }
        });
    }

    // ── navigation ─────────────────────────────────────────────

    public AsyncCommand TestCommand { get; }

    public RelayCommand NextCommand { get; }

    public RelayCommand BackCommand { get; }

    public RelayCommand SkipRestCommand { get; }

    public RelayCommand ApplyCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand SelectAllCommand { get; }

    public WizardStepKind Step
    {
        get => _step;
        private set
        {
            if (Set(ref _step, value))
            {
                Raise();
            }
        }
    }

    public bool IsConnectionStep => Step == WizardStepKind.Connection;

    public bool IsProductsStep => Step == WizardStepKind.Products;

    public bool IsProductStep => Step == WizardStepKind.Product;

    public bool IsSummaryStep => Step == WizardStepKind.Summary;

    public bool IsNewConnection => _isNewConnection;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                Raise();
            }
        }
    }

    /// <summary>Error or hint below the step, next to the buttons.</summary>
    public string? Message { get => _message; private set => Set(ref _message, value); }

    public string Title => _isNewConnection ? "Set up a new connection" : $"Discover products · {_connection.Name}";

    public string StepTitle => Step switch
    {
        WizardStepKind.Connection => "Step 1 · Connection",
        WizardStepKind.Products => "Select products",
        WizardStepKind.Product => $"Product {_productIndex + 1} of {Setups.Count} · {CurrentSetup?.Path}",
        _ => "Summary",
    };

    public IReadOnlyList<WizardStepInfo> Steps
    {
        get
        {
            var list = new List<WizardStepInfo>();
            if (_isNewConnection)
            {
                list.Add(new("Connection", Step == WizardStepKind.Connection, Step > WizardStepKind.Connection));
            }

            list.Add(new("Products", Step == WizardStepKind.Products, Step > WizardStepKind.Products));
            for (var i = 0; i < Setups.Count; i++)
            {
                list.Add(new(Setups[i].Name, Step == WizardStepKind.Product && i == _productIndex,
                    Step == WizardStepKind.Summary || (Step == WizardStepKind.Product && i < _productIndex)));
            }

            list.Add(new("Summary", Step == WizardStepKind.Summary, false));
            return list;
        }
    }

    public bool CanGoBack => !IsBusy && (Step is WizardStepKind.Summary or WizardStepKind.Product || (Step == WizardStepKind.Products && _isNewConnection));

    public bool CanGoNext => !IsBusy && Step switch
    {
        WizardStepKind.Connection => TestPassed,
        WizardStepKind.Products => _test is not null,
        WizardStepKind.Product => true,
        _ => false,
    };

    public string NextText => Step == WizardStepKind.Products && SelectedCount == 0 ? "Continue to summary" : "Next";

    // ── step Connection ────────────────────────────────────────

    public string Url { get => _url; set { if (Set(ref _url, value ?? "")) { Invalidate(); SuggestName(); } } }

    public string Name { get => _name; set { if (Set(ref _name, value ?? "")) { Invalidate(); } } }

    /// <summary>Typed into the PasswordBox; goes straight to DPAPI on "Apply" and is dropped afterwards.</summary>
    public string ApiKey { get => _apiKey; set { if (Set(ref _apiKey, value ?? "")) { Invalidate(); } } }

    public DateTime? Expires { get => _expires; set => Set(ref _expires, value); }

    public int ReminderDays { get => _reminderDays; set => Set(ref _reminderDays, value); }

    public bool AllowHttp { get => _allowHttp; set { if (Set(ref _allowHttp, value)) { Invalidate(); } } }

    public bool ShowHttpOption => Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase);

    public string KeyHelpText => KeyHelp;

    public string TestText { get => _testText; private set => Set(ref _testText, value); }

    public StatusLevel? TestLevel { get => _testLevel; private set => Set(ref _testLevel, value); }

    public bool TestPassed => _test?.Ok == true;

    /// <summary>The four rights of the key (yes / no).</summary>
    public ObservableCollection<RightRow> Rights { get; } = [];

    // ── step Products ──────────────────────────────────────────

    public ObservableCollection<DiscoveryRow> Rows { get; } = [];

    public IReadOnlyList<WizardFilter> Filters { get; private set; } = [];

    public WizardFilter? SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (Set(ref _selectedFilter, value))
            {
                OnPropertyChanged(nameof(Filter));
                OnPropertyChanged(nameof(FilteredRows));
            }
        }
    }

    /// <summary>Key of the filter: <see cref="FilterAll"/>, <see cref="FilterNew"/> or <see cref="FilterConfigured"/>.</summary>
    public string Filter
    {
        get => SelectedFilter?.Key ?? FilterAll;
        set => SelectedFilter = Filters.FirstOrDefault(f => f.Key == value) ?? Filters.FirstOrDefault();
    }

    public IEnumerable<DiscoveryRow> FilteredRows => Filter switch
    {
        FilterNew => Rows.Where(r => !r.IsConfigured),
        FilterConfigured => Rows.Where(r => r.IsConfigured),
        _ => Rows,
    };

    public int SelectedCount => Rows.Count(r => r.IsSelected);

    /// <summary>"dtrack.example.local · 3 products, 6 releases visible to this API key · rights checked 09:14".</summary>
    public string DiscoverySummary => _test is not { Ok: true } t
        ? ""
        : $"{Host} · {Rows.Count} {(Rows.Count == 1 ? "product" : "products")}, {t.Tree.Leaves().Count} {(t.Tree.Leaves().Count == 1 ? "release" : "releases")} visible to this API key · rights checked {_checkedAt.ToLocalTime().ToString("HH:mm", Culture)}";

    public string DefaultsHintText => DefaultsHint;

    public string NextStepHintText => NextStepHint;

    public string RightsFootnoteText => RightsFootnote;

    // ── product steps ──────────────────────────────────────────

    public ObservableCollection<ProductSetup> Setups { get; } = [];

    public ProductSetup? CurrentSetup => Step == WizardStepKind.Product && _productIndex < Setups.Count ? Setups[_productIndex] : null;

    /// <summary>Products left unticked: hidden from the AI.</summary>
    public IReadOnlyList<string> HiddenNames => Rows.Where(r => r.CanSelect && !r.IsSelected).Select(r => r.Name).ToList();

    public string HiddenText => HiddenNames.Count == 0 ? "none" : string.Join(", ", HiddenNames);

    public string ConnectionText => $"{_connection.Name} · {_connection.Url}";

    public string ChangedModesText
    {
        get
        {
            var n = Setups.Sum(s => s.ChangedModes.Count);
            return n == 0 ? "none – all products follow the defaults" : n == 1 ? "1 mode changed" : $"{n} modes changed";
        }
    }

    public string ApplyText => Setups.Count == 1 ? "Apply (1 product)" : $"Apply ({Setups.Count} products)";

    private string Host => Uri.TryCreate(_connection.Url, UriKind.Absolute, out var u) ? u.Host : _connection.Url;

    // ── entry points ───────────────────────────────────────────

    /// <summary>First start and "+ Add connection": empty fields, step "Connection".</summary>
    public void StartNew()
    {
        _isNewConnection = true;
        _connection = new Connection();
        _test = null;
        _url = "";
        _name = "";
        _apiKey = "";
        _expires = null;
        _reminderDays = 7;
        _allowHttp = false;
        Rows.Clear();
        Setups.Clear();
        Filters = [];
        _selectedFilter = null;
        Message = null;
        _productIndex = 0;
        Invalidate();
        _step = WizardStepKind.Connection;
        OnAllPropertiesChanged();
        Raise();
    }

    /// <summary>"Discover products" for an existing connection: reads the product tree with the stored key, starts at "Products".</summary>
    public async Task StartForConnectionAsync(string connectionId)
    {
        StartNew();
        _isNewConnection = false;
        _connection = _ctx.SafeConnections().FirstOrDefault(c => c.Id == connectionId)?.Clone()
                      ?? throw new InvalidOperationException("Connection not found.");
        Step = WizardStepKind.Products;
        IsBusy = true;
        try
        {
            var result = await _ctx.Tester.TestAsync(_connection, persist: true);
            if (!result.Ok)
            {
                Message = result.Error ?? "Connection failed";
                return;
            }

            _ctx.Hierarchy.Remember(_connection.Id, result);
            Accept(result);
        }
        finally
        {
            IsBusy = false;
            Raise();
        }
    }

    // ── actions ────────────────────────────────────────────────

    private void SuggestName()
    {
        OnPropertyChanged(nameof(ShowHttpOption));
        if (Name.Length > 0 || !Uri.TryCreate(Url.Trim(), UriKind.Absolute, out var u))
        {
            return;
        }

        var first = u.Host.Split('.')[0].ToUpperInvariant();
        var name = new string(first.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_').ToArray());
        var taken = _ctx.SafeConnections().Select(i => i.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _name = taken.Contains(name) ? name + "-2" : name;
        OnPropertyChanged(nameof(Name));
    }

    private void Invalidate()
    {
        if (!IsConnectionStep && _test is not null)
        {
            return;
        }

        _test = null;
        TestText = "";
        TestLevel = null;
        Rights.Clear();
        OnPropertyChanged(nameof(TestPassed));
        Raise();
    }

    private Connection Draft() => new()
    {
        Id = _connection.Id,
        Name = Name.Trim(),
        Url = Url.Trim().TrimEnd('/'),
        AllowHttp = AllowHttp,
        IsDefault = _ctx.SafeConnections().Count == 0,
        ReminderDays = ReminderDays,
        KeyExpiresAt = Expires is { } d ? new DateTimeOffset(d.Date.AddHours(12)) : null,
    };

    private async Task TestAsync()
    {
        var draft = Draft();
        try
        {
            ConnectionsViewModel.ValidateDraft(draft);
            if (string.IsNullOrWhiteSpace(ApiKey))
            {
                throw new ConfigurationException("Enter the API key.");
            }

            if (_ctx.SafeConnections().Any(i => i.Name.Equals(draft.Name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ConfigurationException($"A connection named “{draft.Name}” already exists.");
            }
        }
        catch (ConfigurationException ex)
        {
            FailTest(ex.Message);
            return;
        }

        TestText = "Testing …";
        TestLevel = null;
        IsBusy = true;
        ConnectionTestResult result;
        try
        {
            result = await _ctx.Tester.TestAsync(draft, ApiKey.Trim(), persist: false);
        }
        finally
        {
            IsBusy = false;
        }

        if (!result.Ok)
        {
            FailTest(SecretScrubber.Scrub(result.Error ?? "Connection failed", ApiKey));
            return;
        }

        var caps = result.Capabilities!;
        draft.Detected = new DetectedServer(caps.Version, _ctx.Time.GetUtcNow());
        draft.Rights = result.Rights;
        _connection = draft;
        _test = result;
        TestText = $"Connection test passed · Dependency-Track {caps.Version} · {result.Tree.Leaves().Count} releases visible";
        TestLevel = StatusLevel.Ok;
        foreach (var p in DtPermissions.Shown)
        {
            var yes = result.Rights?.Value(p) == RightValue.Yes;
            Rights.Add(new RightRow(p, yes ? new Pill("yes", StatusLevel.Ok) : new Pill("no", StatusLevel.Error), ""));
        }

        OnPropertyChanged(nameof(TestPassed));
        Raise();
    }

    private void FailTest(string message)
    {
        _test = null;
        TestText = message;
        TestLevel = StatusLevel.Error;
        OnPropertyChanged(nameof(TestPassed));
        Raise();
    }

    /// <summary>Fills the discovery table from a passed test.</summary>
    private void Accept(ConnectionTestResult result)
    {
        _test = result;
        _checkedAt = result.Rights?.CheckedAt ?? _ctx.Time.GetUtcNow();
        if (result.Rights is not null)
        {
            _connection.Rights = result.Rights;
        }

        Rows.Clear();
        foreach (var root in result.Tree.Roots)
        {
            var configured = !_isNewConnection && !_connection.IsHidden(root.Uuid);
            var row = new DiscoveryRow(root, result.Tree.LeavesUnder(root.Uuid).Count, _connection.Rights, configured);
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DiscoveryRow.IsSelected))
                {
                    OnPropertyChanged(nameof(SelectedCount));
                    OnPropertyChanged(nameof(NextText));
                }
            };
            Rows.Add(row);
        }

        Filters =
        [
            new(FilterAll, $"{FilterAll} ({Rows.Count})"),
            new(FilterNew, $"{FilterNew} ({Rows.Count(r => !r.IsConfigured)})"),
            new(FilterConfigured, $"{FilterConfigured} ({Rows.Count(r => r.IsConfigured)})"),
        ];
        OnPropertyChanged(nameof(Filters));
        _selectedFilter = Filters[0];
        foreach (var n in new[] { nameof(SelectedFilter), nameof(Filter), nameof(FilteredRows), nameof(SelectedCount), nameof(DiscoverySummary), nameof(Title) })
        {
            OnPropertyChanged(n);
        }
    }

    private void Next()
    {
        Message = null;
        switch (Step)
        {
            case WizardStepKind.Connection when _test is { Ok: true } test:
                Setups.Clear();
                Accept(test);
                Step = WizardStepKind.Products;
                break;

            case WizardStepKind.Products:
                BuildSetups();
                _productIndex = 0;
                Step = Setups.Count > 0 ? WizardStepKind.Product : WizardStepKind.Summary;
                Raise();
                break;

            case WizardStepKind.Product when _productIndex + 1 < Setups.Count:
                _productIndex++;
                Raise();
                break;

            case WizardStepKind.Product:
                Step = WizardStepKind.Summary;
                break;
        }
    }

    private void Back()
    {
        Message = null;
        switch (Step)
        {
            case WizardStepKind.Summary when Setups.Count > 0:
                _productIndex = Setups.Count - 1;
                Step = WizardStepKind.Product;
                break;
            case WizardStepKind.Summary:
            case WizardStepKind.Product when _productIndex == 0:
                Step = WizardStepKind.Products;
                break;
            case WizardStepKind.Product:
                _productIndex--;
                Raise();
                break;
            case WizardStepKind.Products when _isNewConnection:
                Step = WizardStepKind.Connection;
                break;
        }
    }

    /// <summary>"Skip the rest": the remaining products keep the defaults.</summary>
    private void SkipRest() => Step = WizardStepKind.Summary;

    /// <summary>Product steps for the selected rows; keeps choices made earlier in this run.</summary>
    private void BuildSetups()
    {
        var settings = _ctx.SafePermissions();
        var tree = _test!.Tree;
        var keep = Setups.ToDictionary(s => s.Key);
        Setups.Clear();
        foreach (var row in Rows.Where(r => r.IsSelected))
        {
            if (keep.TryGetValue(row.Key, out var existing))
            {
                Setups.Add(existing);
                continue;
            }

            var chain = ProjectScope.From(tree, row.Key).Chain;
            var groups = GroupRights.Groups.Select(g =>
            {
                var inherited = PermissionEvaluator.ResolveGroup(settings, g, _connection.Id, chain).Mode;
                return new GroupModeChoice(g, inherited, LockReason(g));
            }).ToList();
            Setups.Add(new ProductSetup(row, tree.PathOf(row.Key), groups));
        }

        OnPropertyChanged(nameof(ApplyText));
    }

    private string? LockReason(ToolGroup group) => GroupRights.Has(_connection.Rights, group) == false
        ? _connection.Rights!.Value(DtPermissions.ViewPortfolio) != RightValue.Yes
            ? "key lacks " + DtPermissions.ViewPortfolio
            : "key lacks " + DtPermissions.RequiredFor(group)
        : null;

    /// <summary>Saves connection (key once, DPAPI), hidden products, the changed modes and the product tree.</summary>
    private void Apply()
    {
        if (_test is not { Ok: true } test)
        {
            return;
        }

        var key = _isNewConnection ? ApiKey.Trim() : null;
        Connection? before = null;
        Connection saved;
        try
        {
            if (_isNewConnection)
            {
                saved = _connection.Clone();
                saved.ReminderDays = ReminderDays;
                saved.KeyExpiresAt = Expires is { } d ? new DateTimeOffset(d.Date.AddHours(12)) : null;
                saved.HiddenProjects = Rows.Where(r => r.CanSelect && !r.IsSelected).Select(r => r.Key).ToList();
            }
            else
            {
                before = _ctx.Connections.GetAll().FirstOrDefault(c => c.Id == _connection.Id)
                         ?? throw new ConfigurationException($"The connection “{_connection.Name}” no longer exists.");
                saved = before.Clone();
                foreach (var r in Rows.Where(r => r.CanSelect))
                {
                    saved.HiddenProjects.RemoveAll(h => h.Equals(r.Key, StringComparison.OrdinalIgnoreCase));
                    if (!r.IsSelected)
                    {
                        saved.HiddenProjects.Add(r.Key);
                    }
                }

                saved.Rights = _connection.Rights ?? saved.Rights;
            }

            _ctx.Connections.Save(saved, key);
            try
            {
                var changed = Setups.Where(s => s.ChangedModes.Count > 0).ToList();
                if (changed.Count > 0)
                {
                    _ctx.Permissions.Update(settings =>
                    {
                        foreach (var s in changed)
                        {
                            var scope = settings.ForProject(saved.Id, s.Key);
                            scope.Label = s.Path;
                            foreach (var (group, mode) in s.ChangedModes)
                            {
                                scope.Groups[group] = mode;
                            }
                        }
                    });
                }
            }
            catch (Exception ex) when (ex is ConfigurationException or IOException or UnauthorizedAccessException or TimeoutException)
            {
                // Keep both files consistent: undo the connection change.
                if (before is null)
                {
                    _ctx.Connections.Remove(saved.Name);
                }
                else
                {
                    _ctx.Connections.Save(before, null);
                }

                throw;
            }
        }
        catch (Exception ex) when (ex is ConfigurationException or IOException or UnauthorizedAccessException or PlatformNotSupportedException or TimeoutException)
        {
            Message = SecretScrubber.Scrub(ex.Message, key);
            _ctx.Dialogs.Error("Not saved", Message);
            return;
        }

        _apiKey = "";
        OnPropertyChanged(nameof(ApiKey));
        _ctx.Hierarchy.ApplyTree(saved.Id, test.Tree);
        _ctx.NotifyConfigurationChanged();
        var n = Setups.Count;
        _ctx.Dialogs.Info("Products set up", n == 0
            ? $"Products of “{saved.Name}” updated."
            : $"{n} product(s) set up for “{saved.Name}”. Triage write stays blocked until you allow it for a product under “Tools & permissions”.");
        _ctx.Navigate("connections", saved.Id);
    }

    private void Raise()
    {
        foreach (var n in new[]
                 {
                     nameof(IsConnectionStep), nameof(IsProductsStep), nameof(IsProductStep), nameof(IsSummaryStep), nameof(StepTitle), nameof(Steps),
                     nameof(CanGoBack), nameof(CanGoNext), nameof(CurrentSetup), nameof(Title), nameof(ApplyText), nameof(NextText), nameof(IsNewConnection),
                     nameof(HiddenNames), nameof(HiddenText), nameof(ConnectionText), nameof(ChangedModesText),
                 })
        {
            OnPropertyChanged(n);
        }

        NextCommand.RaiseCanExecuteChanged();
        BackCommand.RaiseCanExecuteChanged();
        SkipRestCommand.RaiseCanExecuteChanged();
        ApplyCommand.RaiseCanExecuteChanged();
        TestCommand.RaiseCanExecuteChanged();
    }
}
