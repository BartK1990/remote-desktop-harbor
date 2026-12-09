using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Harbor.Core.Model;
using Harbor.Core.Rdp;
using Harbor.Core.Services;
using Harbor.Core.Ssh;

namespace Harbor.App.ViewModels;

public sealed partial class EntryEditorViewModel : ObservableValidator
{
    private readonly ConnectionEntry _original;
    private readonly IDialogService _dialogs;

    /// <param name="copyOf">
    /// The name of the entry <paramref name="original"/> duplicates (SPEC FR-73): a new entry that already has the
    /// original's passwords, re-encrypted for it, and stays where the original is stored.
    /// </param>
    /// <param name="personal">What this user keeps for the entry on this PC (SPEC FR-76); the form shows the settings as
    /// this PC connects with them.</param>
    public EntryEditorViewModel(ConnectionEntry original, bool isNew, IDialogService dialogs, IEnumerable<string> folders,
        string? copyOf = null, PersonalRdpSettings? personal = null)
    {
        _original = original;
        _dialogs = dialogs;
        IsNew = isNew || copyOf is not null;
        CopyOf = copyOf;
        Folders = folders.ToList();
        _name = original.Name;
        _folder = original.Folder;
        _kind = original.Kind;
        _host = original.Host;
        _port = original.Port;
        _domain = original.Domain;
        _userName = original.UserName;
        // SPEC FR-77: the settings text of an SSH entry holds ssh lines only; the RDP form starts empty then.
        if (original.Kind == EntryKind.Ssh)
        {
            var ssh = SshOptions.Parse(original.RdpSettings);
            (_sshAuthentication, _sshKeyFile) = (ssh.Authentication, ssh.KeyFile);
        }

        RdpSettings = new RdpSettingsEditorViewModel(PersonalRdp.Merge(original.Kind == EntryKind.Ssh ? null : original.RdpSettings, personal, Infrastructure.Monitors.Current()))
        {
            OwnDisplay = personal?.OwnDisplay == true,
            OwnResources = personal?.OwnResources == true,
        };
        _notes = original.Notes;
        _isLocalOnly = original.IsLocalOnly;
        _changePassword = (IsNew && !IsCopy) || !original.HasPassword;
        Accounts = new ObservableCollection<AccountEditorViewModel>(original.Accounts.Select(a => new AccountEditorViewModel(a)));
    }

    public bool IsNew { get; }

    /// <summary>The name of the duplicated entry, or <c>null</c> when this is not a duplicate (SPEC FR-73).</summary>
    public string? CopyOf { get; }

    public bool IsCopy => CopyOf is not null;
    public bool HadPassword => _original.HasPassword;
    public IReadOnlyList<string> Folders { get; }
    public string Title => IsCopy ? $"Duplicate – {CopyOf}" : IsNew ? "New entry" : $"Edit – {_original.Name}";

    [ObservableProperty] private string _name;
    [ObservableProperty] private string? _folder;

    /// <summary>RDP connection, credentials only, other or SSH (SPEC FR-03); the editor shows it as a four-way switch.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRdpConnection), nameof(IsCredentialOnly), nameof(IsOther), nameof(IsSsh), nameof(PasswordLabel))]
    private EntryKind _kind;

    // SPEC FR-77: switching to or from SSH swaps the port while it still has the other kind's default.
    partial void OnKindChanged(EntryKind oldValue, EntryKind newValue)
    {
        var (was, now) = (ConnectionEntry.DefaultPortFor(oldValue), ConnectionEntry.DefaultPortFor(newValue));
        if (was != now && Port == was) Port = now;
    }

    [ObservableProperty] private string? _host;
    [ObservableProperty] private int _port;
    [ObservableProperty] private string? _domain;
    [ObservableProperty] private string? _userName;
    [ObservableProperty] private string? _notes;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStoredPassword), nameof(PasswordRemovalPending))]
    private bool _changePassword;

    [ObservableProperty] private string? _error;

    // ------------------------------------------------------------------ where the entry is stored (SPEC FR-29, ADR-0038)

    /// <summary>Shared-database mode with this PC's vault: the General tab shows where the entry is stored.</summary>
    public bool ShowsStorage { get; private set; }

    /// <summary>A new entry can go to the shared database or this PC; an existing one is moved from the details pane.</summary>
    /// <remarks>
    /// A duplicate starts where its original is and can be kept on this PC (or shared) instead; its copied passwords are
    /// then re-encrypted for the vault it goes to when it is saved (SPEC FR-73).
    /// </remarks>
    public bool CanChangeStorage => IsNew && ShowsStorage && _sharedAvailable;

    private bool _sharedAvailable = true;

    /// <summary>Keep the entry in this PC's local vault only, never in the shared database.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShared), nameof(StorageHint))]
    private bool _isLocalOnly;

    public bool IsShared
    {
        get => !IsLocalOnly;
        set { if (value) IsLocalOnly = false; }
    }

    public string StorageHint => IsCopy && _sharedAvailable
        ? IsLocalOnly
            ? "The copy is kept in this PC's local vault only; nobody else sees it. Its passwords are encrypted for this PC."
            : "The copy is shared with everyone using the shared database."
        : IsLocalOnly
        ? IsNew
            ? _sharedAvailable
                ? "Kept in this PC's local vault only; nobody else sees it. You can move it to the shared database later."
                : "The shared database is offline, so new entries are kept on this PC. You can move it to the shared database later."
            : "Kept in this PC's local vault only. To share it, use More → Move to shared database."
        : IsNew
            ? "Shared with everyone using the shared database."
            : "In the shared database. To keep it on this PC only, use More → Move to this PC only.";

    /// <summary>
    /// Called by the main window in shared-database mode with a local vault: shows the storage choice; while the shared
    /// database is offline a new entry is kept on this PC. SPEC FR-29
    /// </summary>
    public void OfferLocalStorage(bool sharedAvailable)
    {
        ShowsStorage = true;
        _sharedAvailable = sharedAvailable;
        if (IsNew && !sharedAvailable) IsLocalOnly = true;
        OnPropertyChanged(nameof(ShowsStorage));
        OnPropertyChanged(nameof(CanChangeStorage));
        OnPropertyChanged(nameof(StorageHint));
    }

    /// <summary>Where the last validation error is (SPEC FR-46): the tab header and the field to focus.</summary>
    public (string Tab, string Field)? ErrorLocation { get; private set; }

    /// <summary>Set from the PasswordBox in code-behind (PasswordBox cannot bind); cleared by <see cref="RemovePasswordCommand"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordRemovalPending))]
    private string _password = "";

    /// <summary>The stored password is kept: the editor shows "Stored, encrypted" with Replace and Remove. SPEC FR-46</summary>
    public bool ShowStoredPassword => HadPassword && !ChangePassword;

    /// <summary>Saving now removes the stored password.</summary>
    public bool PasswordRemovalPending => HadPassword && ChangePassword && Password.Length == 0;

    [RelayCommand]
    private void ReplacePassword() => ChangePassword = true;

    [RelayCommand]
    private void RemovePassword()
    {
        ChangePassword = true;
        Password = "";
    }

    [RelayCommand]
    private void KeepPassword()
    {
        Password = "";
        ChangePassword = !HadPassword;
    }

    /// <summary>The RDP settings form (SPEC FR-13); only used for RDP connections.</summary>
    public RdpSettingsEditorViewModel RdpSettings { get; }

    /// <summary>Accounts besides the default one above (SPEC FR-09).</summary>
    public ObservableCollection<AccountEditorViewModel> Accounts { get; }

    [RelayCommand]
    private void AddAccount() => Accounts.Add(new AccountEditorViewModel(ConnectionAccount.CreateNew("")));

    [RelayCommand]
    private void RemoveAccount(AccountEditorViewModel? account)
    {
        if (account is not null) Accounts.Remove(account);
    }

    // One bool per switch segment. Unchecking a segment does nothing: checking another one sets the kind.
    public bool IsRdpConnection
    {
        get => Kind == EntryKind.RdpConnection;
        set { if (value) Kind = EntryKind.RdpConnection; }
    }

    public bool IsCredentialOnly
    {
        get => Kind == EntryKind.CredentialOnly;
        set { if (value) Kind = EntryKind.CredentialOnly; }
    }

    public bool IsOther
    {
        get => Kind == EntryKind.Other;
        set { if (value) Kind = EntryKind.Other; }
    }

    /// <summary>SSH connection (SPEC FR-77): no domain, an SSH tab instead of the RDP ones.</summary>
    public bool IsSsh
    {
        get => Kind == EntryKind.Ssh;
        set { if (value) Kind = EntryKind.Ssh; }
    }

    /// <summary>The key's passphrase is the password of an SSH entry that signs in with a key (SPEC FR-77).</summary>
    public string PasswordLabel => IsSsh ? "Password (or key passphrase)" : "Password";

    // ------------------------------------------------------------------ SSH tab (SPEC FR-77, ADR-0057)

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSshPassword), nameof(IsSshKey), nameof(IsSshAgent))]
    private SshAuthentication _sshAuthentication;

    /// <summary>Path of the private key file; only used with <see cref="SshAuthentication.PrivateKey"/>.</summary>
    [ObservableProperty] private string? _sshKeyFile;

    public bool IsSshPassword
    {
        get => SshAuthentication == SshAuthentication.Password;
        set { if (value) SshAuthentication = SshAuthentication.Password; }
    }

    public bool IsSshKey
    {
        get => SshAuthentication == SshAuthentication.PrivateKey;
        set { if (value) SshAuthentication = SshAuthentication.PrivateKey; }
    }

    public bool IsSshAgent
    {
        get => SshAuthentication == SshAuthentication.Agent;
        set { if (value) SshAuthentication = SshAuthentication.Agent; }
    }

    [RelayCommand]
    private void BrowseSshKey()
    {
        if (_dialogs.PickPrivateKeyFile(SshKeyFile) is { } path) SshKeyFile = path;
    }

    [RelayCommand]
    private void ImportRdpFile()
    {
        var path = _dialogs.PickRdpFile();
        if (path is null) return;
        var imported = RdpFile.Import(System.IO.File.ReadAllText(path));
        Host = imported.Host;
        Port = imported.Port;
        Domain = imported.Domain ?? Domain;
        UserName = imported.UserName ?? UserName;
        RdpSettings.Load(imported.RdpSettings);
        Kind = EntryKind.RdpConnection;
        if (string.IsNullOrWhiteSpace(Name) || Name == "New connection")
        {
            Name = System.IO.Path.GetFileNameWithoutExtension(path);
        }
    }

    public bool Validate()
    {
        NormalizeFields();
        (Error, ErrorLocation) = (null, null);
        if (string.IsNullOrWhiteSpace(Name)) Fail("Name is required.", "General", "NameBox");
        else if (IsRdpConnection && string.IsNullOrWhiteSpace(Host)) Fail("Host is required for an RDP connection.", "General", "HostBox");
        else if (IsSsh && string.IsNullOrWhiteSpace(Host)) Fail("Host is required for an SSH connection.", "General", "HostBox");
        else if (Port is < 1 or > 65535) Fail("Port must be between 1 and 65535.", "General", "PortBox");
        else if (Accounts.Any(a => string.IsNullOrWhiteSpace(a.UserName))) Fail("Each additional account needs a user name.", "Accounts", "");
        else if (DuplicateAccount() is { } duplicate) Fail($"The account {duplicate} is listed more than once.", "Accounts", "");
        else if (IsSsh && SshAuthentication == SshAuthentication.PrivateKey && string.IsNullOrWhiteSpace(SshKeyFile))
            Fail("Choose the private key file.", "SSH", "SshKeyFileBox"); // SPEC FR-77
        else if (IsRdpConnection && RdpSettings.Validate() is { } rdpError) Fail(rdpError, "Display", "");
        return Error is null;
    }

    private void Fail(string message, string tab, string field)
    {
        ErrorLocation = (tab, field);
        Error = message;
    }

    /// <summary>
    /// Splits what was pasted into one box (SPEC FR-46): <c>host:port</c> in Host (when Port still has the default, or
    /// the same port) and <c>DOMAIN\user</c> in User name (when Domain is empty), for the entry and every account.
    /// </summary>
    private void NormalizeFields()
    {
        if (Host?.Trim() is { Length: > 0 } host && EntryInput.SplitHostPort(host) is (var h, { } p and >= 1 and <= 65535)
            && (Port == ConnectionEntry.DefaultPortFor(Kind) || Port == p))
        {
            (Host, Port) = (h, p);
        }

        if (IsSsh) return; // SPEC FR-77: SSH user names have no domain, DOMAIN\user is kept as typed

        if (string.IsNullOrWhiteSpace(Domain) && UserName?.Trim() is { Length: > 0 } user && EntryInput.SplitDomainUser(user) is ({ } d, var u))
        {
            (Domain, UserName) = (d, u);
        }

        foreach (var account in Accounts)
        {
            if (string.IsNullOrWhiteSpace(account.Domain) && EntryInput.SplitDomainUser(account.UserName.Trim()) is ({ } ad, var au))
            {
                (account.Domain, account.UserName) = (ad, au);
            }
        }
    }

    private string? DuplicateAccount()
    {
        var entry = BuildEntry();
        return entry.Accounts.Select(entry.QualifiedUserNameFor).Prepend(entry.QualifiedUserName).OfType<string>()
            .GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1)?.Key;
    }

    public ConnectionEntry BuildEntry() => _original with
    {
        Name = Name.Trim(),
        Folder = string.IsNullOrWhiteSpace(Folder) ? null : Folder.Trim(),
        Kind = Kind,
        Host = string.IsNullOrWhiteSpace(Host) ? null : Host.Trim(),
        Port = Port,
        Domain = IsSsh || string.IsNullOrWhiteSpace(Domain) ? null : Domain.Trim(),
        UserName = string.IsNullOrWhiteSpace(UserName) ? null : UserName.Trim(),
        // SPEC FR-77: an SSH entry keeps only its ssh lines in the settings text; the RDP form writes nothing.
        RdpSettings = IsSsh ? new SshOptions(SshAuthentication, SshKeyFile).WriteTo(null)
            : !IsRdpConnection ? null : SplitRdpSettings().Shared,
        Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes,
        Accounts = Accounts.Select(a => a.Build()).ToList(),
        IsLocalOnly = IsNew ? IsLocalOnly : _original.IsLocalOnly,
    };

    /// <summary>What is kept for this user on this PC only (SPEC FR-76); <c>null</c> for nothing.</summary>
    /// <remarks>The monitors picked are kept by position and size, not by number (SPEC FR-75).</remarks>
    public PersonalRdpSettings? BuildPersonalRdp() =>
        IsRdpConnection ? PersonalRdp.WithMonitors(SplitRdpSettings().Personal, RdpSettings.PickedMonitors()) : null;

    private (string? Shared, PersonalRdpSettings? Personal) SplitRdpSettings() =>
        PersonalRdp.Split(RdpSettings.Build(), RdpSettings.OwnDisplay, _original.RdpSettings, RdpSettings.OwnResources);

    public SecretUpdate BuildSecretUpdate() => ToSecretUpdate(ChangePassword, Password);

    public IReadOnlyDictionary<Guid, SecretUpdate> BuildAccountSecretUpdates() =>
        Accounts.ToDictionary(a => a.Id, a => ToSecretUpdate(a.ChangePassword, a.Password));

    internal static SecretUpdate ToSecretUpdate(bool change, string password) =>
        !change ? SecretUpdate.Keep
        : password.Length == 0 ? SecretUpdate.Clear
        : SecretUpdate.Set(password);
}

/// <summary>An additional account in the entry editor (SPEC FR-09).</summary>
public sealed partial class AccountEditorViewModel : ObservableObject
{
    private readonly ConnectionAccount _original;

    public AccountEditorViewModel(ConnectionAccount original)
    {
        _original = original;
        _domain = original.Domain;
        _userName = original.UserName;
        _changePassword = !original.HasPassword;
    }

    public Guid Id => _original.Id;
    public bool HadPassword => _original.HasPassword;

    [ObservableProperty] private string? _domain;
    [ObservableProperty] private string _userName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStoredPassword))]
    private bool _changePassword;

    /// <summary>Set from the PasswordBox in code-behind (PasswordBox cannot bind).</summary>
    public string Password { get; set; } = "";

    /// <summary>The stored password is kept: the row shows "Stored" with Replace. SPEC FR-46</summary>
    public bool ShowStoredPassword => HadPassword && !ChangePassword;

    [RelayCommand]
    private void ReplacePassword() => ChangePassword = true;

    [RelayCommand]
    private void KeepPassword()
    {
        Password = "";
        ChangePassword = false;
    }

    public ConnectionAccount Build() => _original with
    {
        Domain = string.IsNullOrWhiteSpace(Domain) ? null : Domain.Trim(),
        UserName = UserName.Trim(),
    };
}
