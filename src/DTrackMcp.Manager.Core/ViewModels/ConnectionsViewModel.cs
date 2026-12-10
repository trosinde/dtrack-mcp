using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using DTrackMcp.Core;
using DTrackMcp.Core.Connections;
using DTrackMcp.Manager.Core.Mvvm;

namespace DTrackMcp.Manager.Core.ViewModels;

/// <summary>Left-hand list entry of "Connections".</summary>
public sealed record ConnectionListItem(string Id, string Name, string Detail, Pill Status);

/// <summary>One line of the connection test result.</summary>
public sealed record TestLine(string Label, string Value, Pill? Pill = null);

/// <summary>One permission of the key: granted (yes/no/?) and what it unlocks.</summary>
public sealed record RightRow(string Permission, Pill Granted, string Unlocks);

/// <summary>Page "Connections": edit one connection, replace its API key, test the connection.</summary>
public sealed class ConnectionsViewModel : ObservableObject
{
    public const string KeyNote = "API key (stored encrypted, cannot be shown again)";
    public const string RightsNote = "Read from Dependency-Track at every connection test. A mode in “Tools & permissions” can only restrict these rights, never extend them.";
    public const string AuditNote = "The key is shared by the whole area, so Dependency-Track cannot tell who changed what. This comment can.";

    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");

    private readonly ManagerContext _ctx;
    private ConnectionListItem? _selected;
    private Connection? _original;
    private string _name = "";
    private string _url = "";
    private bool _allowHttp;
    private bool _isDefault;
    private DateTime? _expires;
    private int _reminderDays = 7;
    private string _newApiKey = "";
    private bool _replacingKey;
    private bool _isDirty;
    private bool _loading;
    private bool _auditComment = true;
    private string _testHeadline = "";
    private StatusLevel? _testLevel;

    public ConnectionsViewModel(ManagerContext ctx)
    {
        _ctx = ctx;
        AddCommand = new RelayCommand(() => _ctx.Navigate("wizard", null));
        SaveCommand = new RelayCommand(() => Save(), () => IsDirty && _original is not null);
        RemoveCommand = new RelayCommand(Remove, () => _original is not null);
        ReplaceKeyCommand = new RelayCommand(() => ReplacingKey = true, () => _original is not null);
        TestCommand = new AsyncCommand(TestAsync, () => _original is not null, ex => _ctx.Dialogs.Error("Connection test", ex.Message));
        ShowTreeCommand = new RelayCommand(() => _ctx.Navigate("tools", _original?.Id), () => _original is not null);
        DiscoverCommand = new RelayCommand(Discover, () => _original is not null);
        Reload();
    }

    public ObservableCollection<ConnectionListItem> Items { get; } = [];

    public ObservableCollection<TestLine> TestLines { get; } = [];

    public ObservableCollection<RightRow> Rights { get; } = [];

    public RelayCommand AddCommand { get; }

    public RelayCommand SaveCommand { get; }

    public RelayCommand RemoveCommand { get; }

    public RelayCommand ReplaceKeyCommand { get; }

    public AsyncCommand TestCommand { get; }

    /// <summary>Opens "Tools &amp; permissions" for this connection (product tree).</summary>
    public RelayCommand ShowTreeCommand { get; }

    /// <summary>"Discover products": the setup wizard for this connection, starting at the products.</summary>
    public RelayCommand DiscoverCommand { get; }

    public string KeyNoteText => KeyNote;

    public string RightsNoteText => RightsNote;

    public string AuditNoteText => AuditNote;

    /// <summary>Example of the comment, e.g. "Set by mmuster via Claude Code (DTrack MCP) · 2026-12-10 09:14".</summary>
    public string AuditExample => DTrackMcp.Core.Writes.Attribution.Line(Environment.UserName, "Claude Code", _ctx.Time.GetLocalNow());

    /// <summary>Add a comment to every assessment change (default on).</summary>
    public bool AuditComment { get => _auditComment; set => Edit(ref _auditComment, value); }

    public static IReadOnlyList<int> ReminderChoices { get; } = [3, 7, 14, 30];

    public bool HasSelection => _original is not null;

    public bool IsEmpty => Items.Count == 0;

    public ConnectionListItem? Selected
    {
        get => _selected;
        set
        {
            if (value == _selected || value is null && _selected is null)
            {
                return;
            }

            if (_selected is not null && !ConfirmLeave())
            {
                OnPropertyChanged(nameof(Selected));
                return;
            }

            _selected = value;
            OnPropertyChanged(nameof(Selected));
            Load(value?.Id);
        }
    }

    public string Name { get => _name; set => Edit(ref _name, value ?? ""); }

    public string Url { get => _url; set => Edit(ref _url, value ?? ""); }

    public bool AllowHttp { get => _allowHttp; set => Edit(ref _allowHttp, value); }

    public bool IsDefault { get => _isDefault; set => Edit(ref _isDefault, value); }

    public DateTime? Expires { get => _expires; set => Edit(ref _expires, value); }

    public int ReminderDays { get => _reminderDays; set => Edit(ref _reminderDays, value); }

    /// <summary>New API key typed after "Replace"; never filled from the store.</summary>
    public string NewApiKey { get => _newApiKey; set => Edit(ref _newApiKey, value ?? ""); }

    public bool ReplacingKey
    {
        get => _replacingKey;
        set
        {
            if (Set(ref _replacingKey, value))
            {
                OnPropertyChanged(nameof(KeyPlaceholder));
            }
        }
    }

    /// <summary>Masked placeholder: "stored · ••••••••" or "no API key stored".</summary>
    public string KeyPlaceholder => _original is null ? "" : _ctx.Connections.HasApiKey(_original) ? "stored · ••••••••••••" : "no API key stored";

    public string TestHeadline { get => _testHeadline; private set => Set(ref _testHeadline, value); }

    public StatusLevel? TestLevel { get => _testLevel; private set => Set(ref _testLevel, value); }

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

    public void Reload(string? selectId = null)
    {
        var keep = selectId ?? _original?.Id;
        Items.Clear();
        foreach (var i in _ctx.SafeConnections())
        {
            Items.Add(ToItem(i));
        }

        OnPropertyChanged(nameof(IsEmpty));
        _selected = Items.FirstOrDefault(x => x.Id == keep) ?? Items.FirstOrDefault();
        OnPropertyChanged(nameof(Selected));
        Load(_selected?.Id);
    }

    private ConnectionListItem ToItem(Connection i)
    {
        var leaves = _ctx.Hierarchy.TreeOf(i.Id).Leaves().Count;
        var detail = OverviewViewModel.VersionText(i) + (leaves == 0 ? "" : $" · {leaves} releases");
        var s = _ctx.StatusOf(i);
        var pill = s.Level switch
        {
            StatusLevel.Ok => new Pill("OK", StatusLevel.Ok),
            StatusLevel.Warning => new Pill("key " + s.ExpiryText, StatusLevel.Warning),
            _ => OverviewViewModel.StatusPill(s),
        };
        return new ConnectionListItem(i.Id, i.Name, detail, pill);
    }

    private void Load(string? id)
    {
        _loading = true;
        _original = id is null ? null : _ctx.SafeConnections().FirstOrDefault(i => i.Id == id);
        var i = _original ?? new Connection();
        Name = i.Name;
        Url = i.Url;
        AllowHttp = i.AllowHttp;
        IsDefault = i.IsDefault;
        Expires = i.KeyExpiresAt?.LocalDateTime.Date;
        ReminderDays = i.ReminderDays;
        AuditComment = i.AuditComment;
        NewApiKey = "";
        ReplacingKey = false;
        _loading = false;
        IsDirty = false;
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(KeyPlaceholder));
        foreach (var c in new[] { SaveCommand, RemoveCommand, ReplaceKeyCommand, ShowTreeCommand, DiscoverCommand })
        {
            c.RaiseCanExecuteChanged();
        }

        TestCommand.RaiseCanExecuteChanged();
        ShowStored();
    }

    /// <summary>Test panel from the last detection, before a new test runs.</summary>
    private void ShowStored()
    {
        TestLines.Clear();
        Rights.Clear();
        if (_original is not { } i)
        {
            TestHeadline = "";
            TestLevel = null;
            return;
        }

        var caps = i.Detected?.Capabilities;
        TestHeadline = i.Detected is { } d ? $"Last detected {d.DetectedAt.ToLocalTime().ToString("g", Culture)}" : "Not tested yet";
        TestLevel = i.LastAuthFailure is not null ? StatusLevel.Error : null;
        FillDetails(i, caps, i.Rights, _ctx.Hierarchy.TreeOf(i.Id));
    }

    private void FillDetails(Connection i, DTrackMcp.Core.DTrack.ServerCapabilities? caps, KeyRights? rights, DTrackMcp.Core.Hierarchy.ProductTree tree)
    {
        if (caps is not null)
        {
            TestLines.Add(new("Version", "Dependency-Track " + caps.Version, caps.IsSupported ? null : new Pill("not supported", StatusLevel.Error, caps.UnsupportedReason)));
        }

        var s = _ctx.StatusOf(i);
        TestLines.Add(new("Key expires", i.KeyExpiresAt is null ? "no expiry" : s.ExpiryText, OverviewViewModel.ExpiryPill(i, s)));
        if (tree.Count > 0)
        {
            var placeholders = tree.All.Count(n => n.IsPlaceholder);
            TestLines.Add(new("Portfolio access", placeholders == 0 ? "full" : "limited",
                placeholders == 0 ? null : new Pill("limited", StatusLevel.Warning, $"{placeholders} parent project(s) are hidden by Dependency-Track")));
            TestLines.Add(new("Releases visible", tree.Leaves().Count.ToString(Culture)));
        }

        if (i.LastDeprecation is { } dep)
        {
            TestLines.Add(new("Deprecated API", dep, new Pill("update soon", StatusLevel.Warning, "Dependency-Track marked an API call as deprecated – check for a DTrack MCP update")));
        }

        foreach (var p in DtPermissions.Shown)
        {
            var value = rights?.Value(p) ?? RightValue.Unknown;
            var pill = value switch
            {
                RightValue.Yes => new Pill("yes", StatusLevel.Ok),
                RightValue.No => new Pill("no", StatusLevel.Error),
                _ => new Pill("?", null, "Not tested yet"),
            };
            Rights.Add(new RightRow(p, pill, Unlocks(p)));
        }
    }

    private static string Unlocks(string permission) => permission switch
    {
        DtPermissions.ViewPortfolio => "Product tree, releases, components",
        DtPermissions.ViewVulnerability => "Search, Findings, Triage read",
        DtPermissions.ViewPolicyViolation => "Policies",
        DtPermissions.VulnerabilityAnalysisUpdate => "Triage write (still limited by mode)",
        _ => "",
    };

    private void Discover()
    {
        if (_original is { } i)
        {
            _ctx.Navigate("wizard", i.Id);
        }
    }

    private async Task TestAsync()
    {
        if (_original is null)
        {
            return;
        }

        var candidate = Draft();
        try
        {
            ValidateDraft(candidate);
        }
        catch (ConfigurationException ex)
        {
            _ctx.Dialogs.Error("Connection test", ex.Message);
            return;
        }

        TestHeadline = "Testing …";
        TestLevel = null;
        var watch = Stopwatch.StartNew();
        var token = ReplacingKey && !string.IsNullOrWhiteSpace(NewApiKey) ? NewApiKey.Trim() : null;
        var unchanged = !IsDirty || token is null && candidate.Url == _original.Url;
        var result = await _ctx.Tester.TestAsync(candidate, token, persist: unchanged);
        watch.Stop();

        TestLines.Clear();
        Rights.Clear();
        if (!result.Ok)
        {
            TestHeadline = result.Error ?? "Connection failed";
            TestLevel = StatusLevel.Error;
            Items[Items.IndexOf(Items.First(x => x.Id == _original.Id))] = ToItem(_ctx.SafeConnections().FirstOrDefault(i => i.Id == _original.Id) ?? _original);
            return;
        }

        _ctx.Hierarchy.Remember(candidate.Id, result);
        if (unchanged && _ctx.Hierarchy.Applied(candidate.Id) is null)
        {
            _ctx.Hierarchy.Apply(candidate.Id);
        }

        TestHeadline = $"Server reachable · {watch.Elapsed.TotalSeconds.ToString("0.0", Culture)} s";
        TestLevel = StatusLevel.Ok;
        candidate.LastAuthFailure = null;
        FillDetails(candidate, result.Capabilities, result.Rights, result.Tree);
        if (result.Changes.Count > 0 && _ctx.Hierarchy.Applied(candidate.Id) is not null)
        {
            TestLines.Add(new("Product tree", $"{result.Changes.Count} change(s) since applied", new Pill("review", StatusLevel.Warning, "Open “Tools & permissions” to review and apply")));
        }
        if (unchanged)
        {
            _original = _ctx.SafeConnections().FirstOrDefault(i => i.Id == candidate.Id) ?? _original;
            var index = Items.IndexOf(Items.First(x => x.Id == candidate.Id));
            Items[index] = ToItem(_original);
            _selected = Items[index];
            OnPropertyChanged(nameof(Selected));
            _ctx.NotifyConfigurationChanged();
        }
    }

    private Connection Draft()
    {
        var i = _original!.Clone();
        i.Name = Name.Trim();
        i.Url = Url.Trim();
        i.AllowHttp = AllowHttp;
        i.IsDefault = IsDefault;
        i.ReminderDays = ReminderDays;
        i.AuditComment = AuditComment;
        i.KeyExpiresAt = Expires is { } d ? new DateTimeOffset(d.Date.AddHours(12)) : null;
        return i;
    }

    internal static void ValidateDraft(Connection i)
    {
        if (string.IsNullOrWhiteSpace(i.Name) || i.Name.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
        {
            throw new ConfigurationException("Short name: letters, digits, “-” and “_” only, e.g. DTRACK.");
        }

        if (!Uri.TryCreate(i.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            throw new ConfigurationException($"“{i.Url}” is not a valid URL – e.g. https://dtrack.example.local");
        }

        if (uri.Scheme == "http" && !i.AllowHttp)
        {
            throw new ConfigurationException("Plain HTTP sends the API key unencrypted – tick “Allow plain HTTP” for test servers only.");
        }
    }

    public bool Save()
    {
        if (_original is null)
        {
            return true;
        }

        var draft = Draft();
        var otherServer = draft.Url != _original.Url;
        if (otherServer)
        {
            // Another server: what was detected for the old one no longer applies.
            draft.Detected = null;
            draft.LastAuthFailure = null;
            draft.Rights = null;
        }

        var token = ReplacingKey && !string.IsNullOrWhiteSpace(NewApiKey) ? NewApiKey.Trim() : null;
        if (token is not null)
        {
            draft.LastAuthFailure = null;
        }

        try
        {
            ValidateDraft(draft);
            _ctx.Connections.Save(draft, token);
            if (otherServer)
            {
                // Only once saved: a refused save keeps the product tree of the old server.
                _ctx.Hierarchy.Forget(draft.Id);
            }
        }
        catch (Exception ex) when (ex is ConfigurationException or IOException or UnauthorizedAccessException or PlatformNotSupportedException or TimeoutException)
        {
            _ctx.Dialogs.Error("Not saved", SecretScrubber.Scrub(ex.Message, token));
            return false;
        }

        IsDirty = false;
        _ctx.NotifyConfigurationChanged();
        Reload(draft.Id);
        return true;
    }

    private void Remove()
    {
        if (_original is not { } i)
        {
            return;
        }

        if (!_ctx.Dialogs.Confirm("Remove connection", $"Remove {i.Name} and its stored API key?\nThe AI can no longer use this connection. Its product tree is removed; permissions set for it are kept."))
        {
            return;
        }

        try
        {
            _ctx.Connections.Remove(i.Name);
        }
        catch (Exception ex) when (ex is ConfigurationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            _ctx.Dialogs.Error("Not removed", ex.Message);
            return;
        }

        _ctx.Hierarchy.Forget(i.Id);
        IsDirty = false;
        _original = null;
        _ctx.NotifyConfigurationChanged();
        Reload();
    }

    public bool ConfirmLeave()
    {
        if (!IsDirty)
        {
            return true;
        }

        return _ctx.Dialogs.AskSaveChanges($"Save changes to {_original?.Name}?") switch
        {
            true => Save(),
            false => Discard(),
            null => false,
        };
    }

    private bool Discard()
    {
        IsDirty = false;
        return true;
    }

    private void Edit<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (Set(ref field, value, name) && !_loading)
        {
            IsDirty = true;
        }
    }
}
