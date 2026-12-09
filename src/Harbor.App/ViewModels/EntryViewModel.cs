using CommunityToolkit.Mvvm.ComponentModel;
using Harbor.Core.Model;
using Harbor.Core.Rdp;
using Harbor.Core.Ssh;

namespace Harbor.App.ViewModels;

public sealed partial class EntryViewModel : TreeNodeViewModel
{
    public const string NoFolder = "(No folder)";

    public EntryViewModel(ConnectionEntry model)
    {
        _model = model;
        DefaultAccount = new AccountViewModel(this, null);
        UpdateAccounts();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name), nameof(GroupName), nameof(Subtitle), nameof(KindLabel), nameof(HasPassword), nameof(CanLaunch),
        nameof(HasAccounts), nameof(Address), nameof(IsCredentialOnly), nameof(IsOther), nameof(IsRdpConnection), nameof(RdpSummary), nameof(HasNotes),
        nameof(CanConnect), nameof(IsSsh), nameof(SshAuthenticationText),
        nameof(Environment), nameof(EnvironmentLabel), nameof(IsLocalOnly))]
    private ConnectionEntry _model;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInUse), nameof(PresenceText), nameof(PresenceName), nameof(PresenceDetails), nameof(Sessions),
        nameof(SessionsHeader))]
    private IReadOnlyList<ActiveSession> _activeSessions = [];

    /// <summary>The entry's own user name and password; selected when the entry row itself is selected.</summary>
    public AccountViewModel DefaultAccount { get; }

    /// <summary>
    /// One row per account (default first) when the entry has additional accounts; empty otherwise, so a single-account
    /// entry stays one row. SPEC FR-09
    /// </summary>
    public TreeChildren Children { get; } = [];

    public bool HasAccounts => Model.Accounts.Count > 0;

    public string Name => Model.Name;
    public string GroupName => string.IsNullOrWhiteSpace(Model.Folder) ? NoFolder : Model.Folder;
    public bool HasPassword => Model.HasPassword;
    public bool CanLaunch => Model.CanLaunch;
    public bool IsRdpConnection => Model.Kind == EntryKind.RdpConnection;
    public bool IsCredentialOnly => Model.Kind == EntryKind.CredentialOnly;

    /// <summary>Whether Connect does anything: an RDP connection or an SSH connection with a host. SPEC FR-03, FR-77</summary>
    public bool CanConnect => Model.CanConnect;

    /// <summary>An SSH connection (SPEC FR-77): opens a terminal, browses files over SFTP, never opens Remote Desktop.</summary>
    public bool IsSsh => Model.Kind == EntryKind.Ssh;

    /// <summary>How an SSH connection signs in, for the details pane's SSH card (SPEC FR-77); empty for other kinds.</summary>
    public string SshAuthenticationText
    {
        get
        {
            if (!IsSsh) return "";
            var options = SshOptions.Parse(Model.RdpSettings);
            return options.Authentication switch
            {
                SshAuthentication.PrivateKey => string.IsNullOrWhiteSpace(options.KeyFile) ? "Private key file" : $"Private key file {options.KeyFile}",
                SshAuthentication.Agent => "Agent and default keys",
                _ => "Password",
            };
        }
    }

    /// <summary>Credentials of a non-RDP system: never launched (SPEC FR-03, ADR-0033).</summary>
    public bool IsOther => Model.Kind == EntryKind.Other;

    /// <summary>Host (and non-default port) shown in the tree row. SPEC FR-02</summary>
    public string? Address => Model.Address;

    /// <summary>Environment derived from the folder (SPEC FR-49); <c>null</c> when no folder level names one.</summary>
    public EnvironmentKind? Environment => EnvironmentTags.FromFolder(Model.Folder);

    public string? EnvironmentLabel => Environment is { } kind ? EnvironmentTags.Label(kind) : null;

    /// <summary>Pinned by this user (SPEC FR-50); set by the main view model from the settings.</summary>
    [ObservableProperty] private bool _isPinned;

    /// <summary>Kept in this PC's local vault only, next to a shared database (SPEC FR-29).</summary>
    public bool IsLocalOnly => Model.IsLocalOnly;

    public bool HasNotes => !string.IsNullOrWhiteSpace(Model.Notes);

    /// <summary>What this user keeps for the entry on this PC (SPEC FR-76); set by the main window.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RdpSummary))]
    private PersonalRdpSettings? _personalRdp;

    /// <summary>
    /// How the connection opens on this PC, for the details pane; empty for credentials only. SPEC FR-47, FR-76: with the
    /// user's own display settings, or own audio and drives, the Display or Redirect line says it is for this PC.
    /// </summary>
    public IReadOnlyList<RdpSummaryLine> RdpSummary
    {
        get
        {
            if (!IsRdpConnection) return [];
            var lines = Core.Rdp.RdpSummary.Describe(Core.Rdp.PersonalRdp.Merge(Model.RdpSettings, PersonalRdp, Infrastructure.Monitors.Current()));
            if (PersonalRdp is not { } personal) return lines;
            return [.. lines.Select(l =>
                (l.Label == "Display" && personal.OwnDisplay) || (l.Label == "Redirect" && personal.OwnResources)
                    ? l with { Value = $"{l.Value} (this PC)" }
                    : l)];
        }
    }

    /// <summary>Rows of the active-sessions table in the details pane. SPEC FR-33, FR-47</summary>
    public IReadOnlyList<SessionRow> Sessions => ActiveSessions.Select(s => new SessionRow(
        string.IsNullOrWhiteSpace(s.DisplayName) ? s.UserName : s.DisplayName!, s.Email, s.AccountName ?? "—", s.MachineName,
        s.StartedUtc.ToLocalTime().ToString("t", System.Globalization.CultureInfo.CurrentCulture))).ToList();

    public string SessionsHeader => ActiveSessions.Count == 1 ? "1 active session" : $"{ActiveSessions.Count} active sessions";

    public string KindLabel => Model.Kind switch
    {
        EntryKind.RdpConnection => "RDP connection",
        EntryKind.Other => "Other",
        EntryKind.Ssh => "SSH connection",
        _ => "Credentials only",
    };

    public string Subtitle
    {
        get
        {
            var host = Model.Address;
            var user = HasAccounts ? $"{Model.Accounts.Count + 1} accounts" : Model.QualifiedUserName;
            return (user, host) switch
            {
                (null, null) => KindLabel,
                (null, { } h) => h,
                ({ } u, null) => u,
                ({ } u, { } h) => $"{u} @ {h}",
            };
        }
    }

    public bool IsInUse => ActiveSessions.Count > 0;

    public string PresenceText => ActiveSessions.Count switch
    {
        0 => "",
        1 => $"In use by {ActiveSessions[0].DisplayName ?? ActiveSessions[0].UserName}",
        var n => $"In use by {n} users",
    };

    /// <summary>Who is connected, short enough for the tree row next to the in-use dot. SPEC FR-33</summary>
    public string PresenceName => ShortName(ActiveSessions);

    public string PresenceDetails => Describe(ActiveSessions);

    internal static string ShortName(IReadOnlyList<ActiveSession> sessions) => sessions.Count switch
    {
        0 => "",
        1 => string.IsNullOrWhiteSpace(sessions[0].DisplayName) ? sessions[0].UserName : sessions[0].DisplayName!,
        var n => $"{n} users",
    };

    internal static string Describe(IEnumerable<ActiveSession> sessions) => string.Join(System.Environment.NewLine, sessions.Select(s =>
        $"{s.Describe()}{(s.AccountName is { } account ? $" as {account}" : "")} on {s.MachineName}, since {s.StartedUtc.ToLocalTime():t}"));

    /// <summary>The row for <paramref name="accountId"/> (<c>null</c> = default account), or <c>null</c> if it is gone.</summary>
    public AccountViewModel? FindAccount(Guid? accountId) =>
        accountId is null ? DefaultAccount : Children.OfType<AccountViewModel>().FirstOrDefault(a => a.AccountId == accountId);

    public bool Matches(string filter) =>
        string.IsNullOrWhiteSpace(filter)
        || Contains(Model.Name, filter) || Contains(Model.Host, filter) || Contains(Model.UserName, filter)
        || Contains(Model.Folder, filter) || Contains(Model.Notes, filter)
        || Model.Accounts.Any(a => Contains(a.UserName, filter));

    private static bool Contains(string? value, string filter) =>
        value is not null && value.Contains(filter, StringComparison.CurrentCultureIgnoreCase);

    partial void OnModelChanged(ConnectionEntry value) => UpdateAccounts();

    partial void OnActiveSessionsChanged(IReadOnlyList<ActiveSession> value) => UpdateAccountSessions();

    /// <summary>Syncs the account rows with the model, reusing rows by account id so selection and badges survive.</summary>
    private void UpdateAccounts()
    {
        var existing = Children.OfType<AccountViewModel>().Where(a => !a.IsDefault).ToDictionary(a => a.AccountId!.Value);
        var rows = new List<TreeNodeViewModel>();
        if (HasAccounts)
        {
            rows.Add(DefaultAccount);
            foreach (var account in Model.Accounts)
            {
                if (existing.TryGetValue(account.Id, out var row)) row.Account = account;
                else row = new AccountViewModel(this, account);
                rows.Add(row);
            }
        }

        Children.ReplaceWith(rows, Children.Any(c => c.IsSelected));
        DefaultAccount.Refresh();
        foreach (var row in rows.OfType<AccountViewModel>().Where(r => !r.IsDefault)) row.Refresh(); // names use the entry's domain
        UpdateAccountSessions();
    }

    private void UpdateAccountSessions()
    {
        foreach (var row in Children.OfType<AccountViewModel>())
        {
            // Records from older clients name no account; they only show on the entry row.
            row.ActiveSessions = ActiveSessions.Where(s => s.AccountName is not null && s.UsesAccount(row.QualifiedUserName)).ToList();
        }
    }
}

/// <summary>One row of the active-sessions table. SPEC FR-33</summary>
public sealed record SessionRow(string Who, string? Email, string Account, string Machine, string Since);

/// <summary>
/// An account row under an entry with several accounts (SPEC FR-09). <see cref="Account"/> is <c>null</c> for the
/// entry's default account.
/// </summary>
public sealed partial class AccountViewModel(EntryViewModel entry, ConnectionAccount? account) : TreeNodeViewModel
{
    public EntryViewModel Entry { get; } = entry;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name), nameof(QualifiedUserName), nameof(HasPassword))]
    private ConnectionAccount? _account = account;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInUse), nameof(PresenceText), nameof(PresenceName), nameof(PresenceDetails))]
    private IReadOnlyList<ActiveSession> _activeSessions = [];

    public bool IsDefault => Account is null;
    public Guid? AccountId => Account?.Id;
    public string? QualifiedUserName => Entry.Model.QualifiedUserNameFor(Account);
    public string Name => QualifiedUserName ?? "(no user name)";
    public bool HasPassword => Account?.HasPassword ?? Entry.Model.HasPassword;

    public bool IsInUse => ActiveSessions.Count > 0;
    public string PresenceText => IsInUse ? $"In use by {ActiveSessions[0].DisplayName ?? ActiveSessions[0].UserName}" : "";
    public string PresenceName => EntryViewModel.ShortName(ActiveSessions);
    public string PresenceDetails => EntryViewModel.Describe(ActiveSessions);

    /// <summary>Raises change notifications after the entry's model changed (domain and default user come from it).</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);
}
