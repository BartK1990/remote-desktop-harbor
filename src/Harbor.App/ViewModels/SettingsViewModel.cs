using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Harbor.App.Infrastructure;
using Harbor.Core;
using Harbor.Core.Model;
using Harbor.Core.Security;
using Harbor.Core.Ssh;
using Harbor.Data.Providers;
using Harbor.Windows.Security;

namespace Harbor.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly HarborSettings _settings;
    private readonly IDialogService? _dialogs;

    public SettingsViewModel(HarborSettings settings, IDialogService? dialogs = null)
    {
        _settings = settings;
        _dialogs = dialogs;
        _sshClientPath = settings.SshClientPath;
        _useHarborTerminal = settings.SshTerminal == SshTerminal.Harbor;
        _isRemote = settings.StorageMode == StorageMode.Remote;
        _remoteProvider = settings.RemoteProvider;
        _connectionString = SafeGetConnectionString(settings);
        LoadFields(_connectionString);
        _keyScheme = settings.RemoteKeyScheme switch
        {
            PassphraseKeyProtector.SchemeName or DpapiNgKeyProtector.SchemeName => settings.RemoteKeyScheme,
            _ => SignInKeyProtector.SchemeName,
        };
        _convertKey = settings.RemoteKeyConvert;
        _keyDescriptor = settings.RemoteKeyDescriptor;
        _autoMigrate = settings.RemoteAutoMigrate;
        _syncIntervalSeconds = settings.RemoteSyncIntervalSeconds;
        _authMode = settings.AuthMode;
        _anonymousName = settings.AnonymousName;
        _entraClientId = settings.EntraClientId;
        _entraTenantId = settings.EntraTenantId;
        _presenceTtlSeconds = settings.PresenceTtlSeconds;
        _presenceHeartbeatSeconds = settings.PresenceHeartbeatSeconds;
        _keepCredential = settings.KeepCredentialAfterLaunch;
        _confirmProductionConnect = settings.ConfirmProductionConnect;
        _connectInHarborWindow = settings.ConnectInHarborWindow;
        _theme = settings.Theme;
        _uiScale = UiScaleOption.Of(settings.UiScale);
        _openedConnectionString = EffectiveConnectionString;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DbServer) or nameof(DbName) or nameof(DbAuthentication) or nameof(DbUserName) or nameof(DbPassword)
                or nameof(DbEncrypt) or nameof(DbTrustServerCertificate) or nameof(RemoteProvider) or nameof(EditRawConnectionString))
            {
                OnPropertyChanged(nameof(ConnectionStringPreview));
            }
        };
    }

    // What Test and Save would use as the dialog opened; Save keeps the stored string while it is unchanged.
    private readonly string? _openedConnectionString;

    /// <summary>
    /// Colour theme (SPEC FR-08): previewed as soon as it is picked, saved with Save, undone by <see cref="RevertTheme"/>
    /// on Cancel.
    /// </summary>
    [ObservableProperty] private AppTheme _theme;

    partial void OnThemeChanged(AppTheme value) => ThemeService.Apply(value);

    /// <summary>Undoes a theme preview when the dialog is cancelled.</summary>
    public void RevertTheme()
    {
        ThemeService.Apply(_settings.Theme);
        UiScaleService.Apply(_settings.UiScale); // SPEC FR-77
    }

    /// <summary>Sizes of text and icons offered (SPEC FR-77).</summary>
    public IReadOnlyList<UiScaleOption> UiScales { get; } = UiScaleOption.All;

    /// <summary>
    /// Size of text and icons (SPEC FR-77): previewed as soon as it is picked like the theme, saved with Save, undone by
    /// <see cref="RevertTheme"/> on Cancel.
    /// </summary>
    [ObservableProperty] private UiScaleOption _uiScale;

    partial void OnUiScaleChanged(UiScaleOption value) => UiScaleService.Apply(value.Scale);

    /// <summary>
    /// The connection string the fields produce, with the password masked (SPEC FR-45, NFR-12); <c>null</c> while the
    /// raw text is edited or the fields are incomplete.
    /// </summary>
    public string? ConnectionStringPreview => ShowFields ? ConnectionStringMask.Apply(BuildFromFields()) : null;

    /// <summary>Outcome of the last Test connection: <c>true</c> OK, <c>false</c> failed, <c>null</c> not run or running.</summary>
    [ObservableProperty] private bool? _testOk;

    public IEnumerable<string> Providers => DatabaseProviders.Names.Where(n => n != SqliteProvider.ProviderName);

    public IReadOnlyList<KeyValuePair<DatabaseAuthentication, string>> DbAuthenticationOptions { get; } =
    [
        new(DatabaseAuthentication.Windows, "Windows account (integrated)"),
        new(DatabaseAuthentication.SqlLogin, "SQL Server login (user + password)"),
        new(DatabaseAuthentication.EntraId, "Microsoft Entra ID (signed-in account)"),
        new(DatabaseAuthentication.EntraIdInteractive, "Microsoft Entra ID (interactive prompt)"),
    ];

    public string AboutText => $"{AppInfo.ProductName} · {AppInfo.Description}";
    public string RepositoryUrl => AppInfo.RepositoryUrl;
    public string DocumentationUrl => AppInfo.DocumentationUrl;
    /// <summary>Path of the <c>ssh.exe</c> to use; empty = Windows OpenSSH, then the PATH (SPEC FR-79).</summary>
    [ObservableProperty] private string? _sshClientPath;

    /// <summary>
    /// Harbor's own terminal (true, default) or OpenSSH (false) opens SSH connections; read when connecting, so a change
    /// needs no restart (SPEC FR-83, ADR-0060).
    /// </summary>
    [ObservableProperty] private bool _useHarborTerminal;

    /// <summary>The OpenSSH half of <see cref="UseHarborTerminal"/>, for the radio buttons.</summary>
    public bool UseOpenSsh
    {
        get => !UseHarborTerminal;
        set => UseHarborTerminal = !value;
    }

    partial void OnUseHarborTerminalChanged(bool value) => OnPropertyChanged(nameof(UseOpenSsh));

    /// <summary>The app's own known_hosts file, shown on the SSH tab (SPEC FR-80).</summary>
    public string KnownHostsPath => AppPaths.KnownHostsFile;

    [RelayCommand]
    private void BrowseSshClient()
    {
        if (_dialogs?.PickExecutable(SshClientPath) is { } path) SshClientPath = path;
    }

    // Opens the folder of the app's known_hosts file; it is created first so Explorer has something to show.
    [RelayCommand]
    private static void OpenSshFolder()
    {
        System.IO.Directory.CreateDirectory(AppPaths.SshDirectory);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppPaths.SshDirectory) { UseShellExecute = true });
    }

    public string DataDirectory => AppPaths.DataDirectory + (AppPaths.IsPortable ? "  (portable mode)" : "");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLocal))]
    private bool _isRemote;

    // The string the fields were loaded from, so keywords the form does not show survive editing. SPEC FR-27
    private string? _baseConnectionString;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SupportsFields), nameof(ShowFields))]
    private string _remoteProvider;

    [ObservableProperty] private string? _connectionString;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowFields))]
    private bool _editRawConnectionString;

    [ObservableProperty] private string? _dbServer;
    [ObservableProperty] private string? _dbName = "Harbor";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesSqlLogin))]
    private DatabaseAuthentication _dbAuthentication;

    [ObservableProperty] private string? _dbUserName;
    [ObservableProperty] private string? _dbPassword;
    [ObservableProperty] private bool _dbEncrypt = true;
    [ObservableProperty] private bool _dbTrustServerCertificate;
    [ObservableProperty] private bool _createDatabaseIfMissing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UseSignInKey), nameof(UseDpapiNg), nameof(UsePassphrase))]
    private string _keyScheme;

    [ObservableProperty] private bool _convertKey;

    [ObservableProperty] private string? _keyDescriptor;
    [ObservableProperty] private bool _autoMigrate;
    [ObservableProperty] private int _syncIntervalSeconds;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UseWindowsAuth), nameof(UseEntraId), nameof(UseAnonymous))]
    private AuthMode _authMode;

    [ObservableProperty] private string? _anonymousName;

    [ObservableProperty] private string? _entraClientId;
    [ObservableProperty] private string? _entraTenantId;
    [ObservableProperty] private int _presenceTtlSeconds;
    [ObservableProperty] private int _presenceHeartbeatSeconds;
    [ObservableProperty] private bool _keepCredential;
    [ObservableProperty] private bool _confirmProductionConnect;

    /// <summary>Connect opens Harbor's resizable Remote Desktop window instead of mstsc (SPEC FR-67).</summary>
    [ObservableProperty] private bool _connectInHarborWindow;
    [ObservableProperty] private string? _testResult;
    [ObservableProperty] private string? _error;

    // Radio-button partners: only a check changes the mode. An uncheck is just WPF clearing the other button of the
    // pair and must not flip the setting (that made the dialog show and save the wrong storage mode). SPEC FR-26
    public bool IsLocal
    {
        get => !IsRemote;
        set { if (value) IsRemote = false; }
    }

    // ADR-0016, ADR-0018: "Not protected" – the key is stored unencrypted in the database (scheme name `sign-in`).
    public bool UseSignInKey
    {
        get => KeyScheme == SignInKeyProtector.SchemeName;
        set { if (value) KeyScheme = SignInKeyProtector.SchemeName; }
    }

    public bool UseDpapiNg
    {
        get => KeyScheme == DpapiNgKeyProtector.SchemeName;
        set { if (value) KeyScheme = DpapiNgKeyProtector.SchemeName; }
    }

    public bool UsePassphrase
    {
        get => KeyScheme == PassphraseKeyProtector.SchemeName;
        set { if (value) KeyScheme = PassphraseKeyProtector.SchemeName; }
    }

    public bool UseWindowsAuth
    {
        get => AuthMode == AuthMode.Windows;
        set { if (value) AuthMode = AuthMode.Windows; }
    }

    public bool UseEntraId
    {
        get => AuthMode == AuthMode.EntraId;
        set { if (value) AuthMode = AuthMode.EntraId; }
    }

    public bool UseAnonymous
    {
        get => AuthMode == AuthMode.Anonymous;
        set { if (value) AuthMode = AuthMode.Anonymous; }
    }

    private IServerDatabaseProvider? ServerProvider =>
        DatabaseProviders.Names.Contains(RemoteProvider, StringComparer.OrdinalIgnoreCase)
            ? DatabaseProviders.Get(RemoteProvider) as IServerDatabaseProvider
            : null;

    public bool SupportsFields => ServerProvider is not null;
    public bool ShowFields => SupportsFields && !EditRawConnectionString;
    public bool UsesSqlLogin => DbAuthentication == DatabaseAuthentication.SqlLogin;

    private bool _switchingEditor;

    partial void OnEditRawConnectionStringChanged(bool value)
    {
        if (ServerProvider is null || _switchingEditor) return;
        if (value)
        {
            ConnectionString = BuildFromFields();
        }
        else
        {
            LoadFields(ConnectionString);
        }
    }

    partial void OnRemoteProviderChanged(string value)
    {
        if (!SupportsFields) EditRawConnectionString = true;
    }

    /// <summary>The connection string that Test and Save use: the form fields, or the raw text when edited directly.</summary>
    public string? EffectiveConnectionString => ShowFields ? BuildFromFields() : ConnectionString;

    private string? BuildFromFields()
    {
        if (ServerProvider is not { } provider || string.IsNullOrWhiteSpace(DbServer)) return null;
        try
        {
            return provider.BuildConnectionString(new DatabaseServerConnection
            {
                Server = DbServer,
                Database = DbName ?? "",
                Authentication = DbAuthentication,
                UserName = DbUserName,
                Password = DbPassword,
                Encrypt = DbEncrypt,
                TrustServerCertificate = DbTrustServerCertificate,
            }, _baseConnectionString);
        }
        catch (ArgumentException)
        {
            return null; // the saved string is unparsable; Validate reports it
        }
    }

    private void LoadFields(string? connectionString)
    {
        if (ServerProvider is not { } provider || string.IsNullOrWhiteSpace(connectionString)) return;
        if (!provider.CanEditAsFields(connectionString))
        {
            // Something the form cannot show (e.g. another Entra method): keep it as typed instead of losing it.
            _switchingEditor = true;
            EditRawConnectionString = true;
            _switchingEditor = false;
            TestResult = "This connection string uses options the form cannot show, so it is edited as text.";
            return;
        }

        _baseConnectionString = connectionString;
        var fields = provider.ParseConnectionString(connectionString);
        DbServer = fields.Server;
        DbName = fields.Database;
        DbAuthentication = fields.Authentication;
        DbUserName = fields.UserName;
        DbPassword = fields.Password;
        DbEncrypt = fields.Encrypt;
        DbTrustServerCertificate = fields.TrustServerCertificate;
    }

    [RelayCommand]
    private async Task TestConnectionAsync()
    {
        TestResult = "Connecting…";
        TestOk = null;
        try
        {
            var connectionString = EffectiveConnectionString ?? "";
            var created = CreateDatabaseIfMissing && await EnsureDatabaseAsync(connectionString);
            var provider = DatabaseProviders.Get(RemoteProvider);
            await using var connection = provider.CreateConnection(connectionString);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await connection.OpenAsync(timeout.Token);
            TestResult = $"OK – {(created ? "created and " : "")}connected to {connection.DataSource} / {connection.Database}";
            TestOk = true;
        }
        catch (Exception ex)
        {
            TestResult = $"Failed: {ex.Message}";
            TestOk = false;
        }
    }

    /// <summary>Runs the one-time actions of Save that need the network. Returns false (with <see cref="Error"/>) on failure.</summary>
    public async Task<bool> PrepareSaveAsync()
    {
        if (!IsRemote || !CreateDatabaseIfMissing) return true;
        try
        {
            await EnsureDatabaseAsync(EffectiveConnectionString ?? "");
            return true;
        }
        catch (Exception ex)
        {
            Error = $"The database could not be created: {ex.Message} Untick \"Create the database\" to save anyway.";
            return false;
        }
    }

    private async Task<bool> EnsureDatabaseAsync(string connectionString)
    {
        if (ServerProvider is not { } provider) return false;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        return await provider.EnsureDatabaseExistsAsync(connectionString, timeout.Token);
    }

    public bool Validate()
    {
        Error = null;
        if (IsRemote && ShowFields && string.IsNullOrWhiteSpace(DbServer)) Error = "Enter the database server name or IP address.";
        else if (IsRemote && ShowFields && string.IsNullOrWhiteSpace(DbName)) Error = "Enter the database name.";
        else if (IsRemote && ShowFields && UsesSqlLogin && string.IsNullOrWhiteSpace(DbUserName)) Error = "Enter the SQL Server login name.";
        else if (IsRemote && string.IsNullOrWhiteSpace(EffectiveConnectionString)) Error = "A valid connection string is required for a shared database.";
        else if (IsRemote && UseDpapiNg && string.IsNullOrWhiteSpace(KeyDescriptor))
            Error = "Enter a DPAPI-NG descriptor, e.g. SID=S-1-5-21-…, of the AD group that may read the vault.";
        else if (UseEntraId && string.IsNullOrWhiteSpace(EntraClientId)) Error = "Entra ID sign-in needs the app registration's client id.";
        else if (UseAnonymous && string.IsNullOrWhiteSpace(AnonymousName)) Error = "Enter your name so others can see who is connected.";
        else if (PresenceHeartbeatSeconds * 2 > PresenceTtlSeconds) Error = "Heartbeat must be at most half of the session timeout.";
        return Error is null;
    }

    /// <summary>
    /// Writes the dialog into the settings. Returns whether anything besides the theme, the size of text and icons and
    /// the SSH terminal changed, i.e. whether the app must restart to apply it; those apply live (SPEC FR-08, FR-77,
    /// FR-83).
    /// </summary>
    public bool Apply()
    {
        var before = SnapshotWithoutTheme();
        _settings.Theme = Theme;
        _settings.UiScale = UiScale.Scale;
        _settings.StorageMode = IsRemote ? StorageMode.Remote : StorageMode.Local;
        _settings.RemoteProvider = RemoteProvider;
        // Re-protecting an unchanged string gives new ciphertext; keep it so an unchanged dialog needs no restart.
        if (IsRemote && (_settings.RemoteConnectionStringProtected is null
                         || !string.Equals(EffectiveConnectionString, _openedConnectionString, StringComparison.Ordinal)))
        {
            // Stored DPAPI-protected only, never logged (it may hold a SQL login password). NFR-12
            SettingsStore.SetRemoteConnectionString(_settings, EffectiveConnectionString);
        }

        _settings.RemoteKeyScheme = KeyScheme;
        _settings.RemoteKeyConvert = IsRemote && ConvertKey;
        _settings.RemoteKeyDescriptor = string.IsNullOrWhiteSpace(KeyDescriptor) ? null : KeyDescriptor.Trim();
        _settings.RemoteAutoMigrate = AutoMigrate;
        _settings.RemoteSyncIntervalSeconds = Math.Max(10, SyncIntervalSeconds);
        _settings.AuthMode = AuthMode;
        _settings.AnonymousName = string.IsNullOrWhiteSpace(AnonymousName) ? null : AnonymousName.Trim();
        _settings.EntraClientId = string.IsNullOrWhiteSpace(EntraClientId) ? null : EntraClientId.Trim();
        _settings.EntraTenantId = string.IsNullOrWhiteSpace(EntraTenantId) ? "organizations" : EntraTenantId.Trim();
        _settings.PresenceTtlSeconds = PresenceTtlSeconds;
        _settings.PresenceHeartbeatSeconds = PresenceHeartbeatSeconds;
        _settings.KeepCredentialAfterLaunch = KeepCredential;
        _settings.ConfirmProductionConnect = ConfirmProductionConnect;
        _settings.ConnectInHarborWindow = ConnectInHarborWindow;
        _settings.SshClientPath = string.IsNullOrWhiteSpace(SshClientPath) ? null : SshClientPath.Trim(); // SPEC FR-79
        _settings.SshTerminal = UseHarborTerminal ? SshTerminal.Harbor : SshTerminal.OpenSsh; // SPEC FR-83
        return SnapshotWithoutTheme() != before;
    }

    private string SnapshotWithoutTheme()
    {
        var (theme, scale, terminal) = (_settings.Theme, _settings.UiScale, _settings.SshTerminal);
        (_settings.Theme, _settings.UiScale, _settings.SshTerminal) = (default, default, default);
        try
        {
            return SettingsStore.Serialize(_settings);
        }
        finally
        {
            (_settings.Theme, _settings.UiScale, _settings.SshTerminal) = (theme, scale, terminal);
        }
    }

    // Opens one of the AppInfo links in the default browser. SPEC FR-45
    [RelayCommand]
    private static void OpenLink(string? url)
    {
        if (url is AppInfo.RepositoryUrl or AppInfo.DocumentationUrl)
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
    }

    [RelayCommand]
    private static void OpenDataFolder() =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppPaths.DataDirectory) { UseShellExecute = true });

    private static string? SafeGetConnectionString(HarborSettings settings)
    {
        try
        {
            return SettingsStore.GetRemoteConnectionString(settings);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null; // settings copied from another user/machine
        }
    }
}
