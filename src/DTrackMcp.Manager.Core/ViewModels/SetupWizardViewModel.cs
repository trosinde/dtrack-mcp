using System.Collections.ObjectModel;
using DTrackMcp.Core;
using DTrackMcp.Core.Connections;
using DTrackMcp.Core.DTrack;
using DTrackMcp.Manager.Core.Mvvm;

namespace DTrackMcp.Manager.Core.ViewModels;

/// <summary>A top-level product in step 2: ticked = visible to the AI (with everything below it).</summary>
public sealed class WizardProject(DTrackMcp.Core.Hierarchy.ProjectNode project, string detail, bool visible) : ObservableObject
{
    private bool _visible = visible;

    /// <summary>Project UUID.</summary>
    public string Key => project.Uuid;

    public string Name => project.Label;

    /// <summary>"4 releases" or "not visible · placeholder".</summary>
    public string Detail => detail;

    public bool Visible { get => _visible; set => Set(ref _visible, value); }
}

/// <summary>First start and "+ Connection": 1 Connection, 2 Products, 3 MCP clients, 4 Done.</summary>
public sealed class SetupWizardViewModel : ObservableObject
{
    public static readonly IReadOnlyList<string> StepTitles = ["Connection", "Products", "MCP clients", "Done"];

    public const string KeyHelp = "Use an API key of a team (or, from 5.2, a service account) with VIEW_PORTFOLIO, VIEW_VULNERABILITY and VIEW_POLICY_VIOLATION; for assessments also VULNERABILITY_ANALYSIS_UPDATE. Dependency-Track shows the key only once.";
    public const string KeyStorage = "The API key is stored encrypted for this Windows user and cannot be shown again.";

    private readonly ManagerContext _ctx;
    private int _step;
    private string _url = "";
    private string _name = "";
    private string _apiKey = "";
    private DateTime? _expires;
    private bool _allowHttp;
    private string _testText = "";
    private StatusLevel? _testLevel;
    private ConnectionTestResult? _test;
    private Connection? _draft;
    private string _filter = "";

    public SetupWizardViewModel(ManagerContext ctx, ClientsViewModel clients)
    {
        _ctx = ctx;
        Clients = clients;
        TestCommand = new AsyncCommand(TestAsync, () => Step == 0, ex => Fail(ex.Message));
        NextCommand = new RelayCommand(Next, CanNext);
        BackCommand = new RelayCommand(() => Step--, () => Step is 1 or 2);
        SkipCommand = new RelayCommand(() => _ctx.Navigate("overview", null));
        AllCommand = new RelayCommand(() => SetAll(true));
        NoneCommand = new RelayCommand(() => SetAll(false));
    }

    public ClientsViewModel Clients { get; }

    public ObservableCollection<WizardProject> Projects { get; } = [];

    public ObservableCollection<WizardProject> FilteredProjects { get; } = [];

    public ObservableCollection<RightRow> Rights { get; } = [];

    public AsyncCommand TestCommand { get; }

    public RelayCommand NextCommand { get; }

    public RelayCommand BackCommand { get; }

    public RelayCommand SkipCommand { get; }

    public RelayCommand AllCommand { get; }

    public RelayCommand NoneCommand { get; }

    public string KeyHelpText => KeyHelp;

    public string KeyStorageText => KeyStorage;

    public int Step
    {
        get => _step;
        private set
        {
            if (Set(ref _step, value))
            {
                foreach (var n in new[] { nameof(IsConnectionStep), nameof(IsProjectsStep), nameof(IsClientsStep), nameof(IsDoneStep), nameof(NextText), nameof(StepText) })
                {
                    OnPropertyChanged(n);
                }

                Refresh();
            }
        }
    }

    public string StepText => $"Step {Step + 1} of {StepTitles.Count} · {StepTitles[Step]}";

    public bool IsConnectionStep => Step == 0;

    public bool IsProjectsStep => Step == 1;

    public bool IsClientsStep => Step == 2;

    public bool IsDoneStep => Step == 3;

    public string NextText => Step switch
    {
        0 => "Next: products",
        1 => "Next: MCP clients",
        2 => "Finish",
        _ => "Open overview",
    };

    public string Url { get => _url; set { if (Set(ref _url, value ?? "")) { Invalidate(); SuggestName(); } } }

    public string Name { get => _name; set { if (Set(ref _name, value ?? "")) { Invalidate(); } } }

    public string ApiKey { get => _apiKey; set { if (Set(ref _apiKey, value ?? "")) { Invalidate(); } } }

    public DateTime? Expires { get => _expires; set => Set(ref _expires, value); }

    public bool AllowHttp { get => _allowHttp; set { if (Set(ref _allowHttp, value)) { Invalidate(); } } }

    public bool ShowHttpOption => Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase);

    public string TestText { get => _testText; private set => Set(ref _testText, value); }

    public StatusLevel? TestLevel { get => _testLevel; private set => Set(ref _testLevel, value); }

    public bool TestPassed => _test?.Ok == true;

    public string Filter
    {
        get => _filter;
        set
        {
            if (Set(ref _filter, value ?? ""))
            {
                ApplyFilter();
            }
        }
    }

    public string ProjectsSummary => $"{Projects.Count(p => p.Visible)} of {Projects.Count} products visible to the AI. Hidden products are refused with “no access”; you can change this later under “Tools & permissions”.";

    public string DoneText => _draft is null ? "" : $"{_draft.Name} is ready. Restart your AI client and ask: “Which releases on {_draft.Name} are affected by CVE-2021-44228?”";

    /// <summary>Starts with empty fields (first start, "+ Connection").</summary>
    public void StartNew()
    {
        _url = "";
        _name = "";
        _apiKey = "";
        _expires = null;
        _allowHttp = false;
        _draft = null;
        Projects.Clear();
        FilteredProjects.Clear();
        Invalidate();
        OnAllPropertiesChanged();
        _step = -1;
        Step = 0;
    }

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
        _test = null;
        TestText = "";
        TestLevel = null;
        Rights.Clear();
        OnPropertyChanged(nameof(TestPassed));
        NextCommand.RaiseCanExecuteChanged();
    }

    private Connection Draft() => new()
    {
        Id = _draft?.Id ?? Guid.NewGuid().ToString("N"),
        Name = Name.Trim(),
        Url = Url.Trim().TrimEnd('/'),
        AllowHttp = AllowHttp,
        IsDefault = _ctx.SafeConnections().Count == 0,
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
            Fail(ex.Message);
            return;
        }

        TestText = "Testing …";
        TestLevel = null;
        var result = await _ctx.Tester.TestAsync(draft, ApiKey.Trim(), persist: false);
        _test = result;
        _draft = draft;
        if (!result.Ok)
        {
            Fail(result.Error ?? "Connection failed");
            return;
        }

        var caps = result.Capabilities!;
        draft.Detected = new DetectedServer(caps.Version, _ctx.Time.GetUtcNow());
        draft.Rights = result.Rights;
        TestText = $"Connection test passed · Dependency-Track {caps.Version} · {result.Tree.Leaves().Count} releases visible";
        TestLevel = StatusLevel.Ok;
        foreach (var p in DtPermissions.Shown)
        {
            var yes = result.Rights?.Value(p) == RightValue.Yes;
            Rights.Add(new RightRow(p, yes ? new Pill("yes", StatusLevel.Ok) : new Pill("no", StatusLevel.Error), ""));
        }

        OnPropertyChanged(nameof(TestPassed));
        NextCommand.RaiseCanExecuteChanged();
    }

    private void Fail(string message)
    {
        TestText = message;
        TestLevel = StatusLevel.Error;
        OnPropertyChanged(nameof(TestPassed));
        NextCommand.RaiseCanExecuteChanged();
    }

    private bool CanNext() => Step != 0 || TestPassed;

    private void Next()
    {
        switch (Step)
        {
            case 0 when _test is { Ok: true } test:
                Projects.Clear();
                foreach (var p in test.Tree.Roots)
                {
                    var leaves = test.Tree.LeavesUnder(p.Uuid).Count;
                    var detail = p.IsPlaceholder ? $"parent not visible · {leaves} releases" : leaves == 1 ? "1 release" : $"{leaves} releases";
                    var item = new WizardProject(p, detail, true);
                    item.PropertyChanged += (_, _) => OnPropertyChanged(nameof(ProjectsSummary));
                    Projects.Add(item);
                }

                ApplyFilter();
                Step = 1;
                break;
            case 1:
                if (Save())
                {
                    Step = 2;
                }

                break;
            case 2:
                Step = 3;
                break;
            case 3:
                _ctx.Navigate("overview", null);
                break;
        }
    }

    /// <summary>Stores connection, API key and hidden projects; the key goes straight to DPAPI.</summary>
    private bool Save()
    {
        var draft = _draft!;
        draft.HiddenProjects = Projects.Where(p => !p.Visible).Select(p => p.Key).ToList();
        try
        {
            _ctx.Connections.Save(draft, ApiKey.Trim());
        }
        catch (Exception ex) when (ex is ConfigurationException or IOException or UnauthorizedAccessException or PlatformNotSupportedException or TimeoutException)
        {
            _ctx.Dialogs.Error("Not saved", SecretScrubber.Scrub(ex.Message, ApiKey));
            return false;
        }

        _apiKey = "";
        OnPropertyChanged(nameof(ApiKey));
        _ctx.Hierarchy.ApplyTree(draft.Id, _test!.Tree);
        _ctx.NotifyConfigurationChanged();
        OnPropertyChanged(nameof(DoneText));
        return true;
    }

    private void SetAll(bool visible)
    {
        foreach (var p in FilteredProjects)
        {
            p.Visible = visible;
        }
    }

    private void ApplyFilter()
    {
        FilteredProjects.Clear();
        foreach (var p in Projects.Where(p => Filter.Length == 0 || p.Name.Contains(Filter, StringComparison.OrdinalIgnoreCase) || p.Key.Contains(Filter, StringComparison.OrdinalIgnoreCase)))
        {
            FilteredProjects.Add(p);
        }

        OnPropertyChanged(nameof(ProjectsSummary));
    }

    private void Refresh()
    {
        BackCommand.RaiseCanExecuteChanged();
        NextCommand.RaiseCanExecuteChanged();
        TestCommand.RaiseCanExecuteChanged();
        if (Step == 2)
        {
            Clients.Refresh();
        }
    }
}
