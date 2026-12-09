using Harbor.Core;
using Harbor.Core.Identity;
using Harbor.Core.Rdp;
using Harbor.Core.Security;
using Harbor.Core.Services;
using Harbor.Core.Storage;
using Harbor.Core.Transfer;
using Harbor.Core.Ssh;
using Harbor.Core.Transfer.Rdp;
using Harbor.Data;
using Harbor.Data.Providers;
using Harbor.Windows.Identity;
using Harbor.Windows.Rdp;
using Harbor.Windows.Security;
using Harbor.Windows.Ssh;
using Harbor.Windows.Transfer;

namespace Harbor.App.Infrastructure;

/// <summary>Composition root: turns settings into a signed-in user, an open workspace and services.</summary>
public sealed class AppHost : IAsyncDisposable
{
    private readonly NetworkShareConnector _shares = new();

    private AppHost(HarborSettings settings, UserIdentity user, HarborWorkspace workspace, SessionPresenceService presence,
        IRdpLauncher launcher)
    {
        Settings = settings;
        User = user;
        Workspace = workspace;
        Presence = presence;
        Launcher = launcher;
        // SPEC FR-79, ADR-0059: ssh.exe in its own window; this exe is its askpass helper.
        Ssh = new SshLauncher(settings.SshClientPath, AppInfo.ExecutablePath, ex => Log.Error("SSH askpass failed", ex));
        // SPEC FR-83, ADR-0060: Harbor's own terminal, this exe in a console window.
        HarborTerminal = new HarborTerminalLauncher(AppInfo.ExecutablePath, ex => Log.Error("SSH terminal hand-off failed", ex));
        // SPEC FR-60, FR-61, ADR-0039: the share is (re)connected with the entry's account before every attempt.
        Transfers = new TransferQueue(new TransferJournal(AppPaths.TransfersDirectory), prepare: ConnectSharesAsync,
            onError: ex => Log.Error("File transfer journal", ex));
    }

    public HarborSettings Settings { get; }
    public UserIdentity User { get; }
    public HarborWorkspace Workspace { get; }
    public SessionPresenceService Presence { get; }
    public IRdpLauncher Launcher { get; }

    /// <summary>Opens SSH connections in Windows OpenSSH (SPEC FR-79).</summary>
    public ISshLauncher Ssh { get; }

    /// <summary>Opens SSH connections in Harbor's own terminal (SPEC FR-83, ADR-0060).</summary>
    public HarborTerminalLauncher HarborTerminal { get; }

    /// <summary>Resumable file transfers to and from entries' hosts over a network share (SPEC FR-60).</summary>
    public TransferQueue Transfers { get; }

    /// <summary>Transfers through the Remote Desktop connection, copied by a helper in the session (SPEC FR-63).</summary>
    public RdpTransferKit RdpTransfers { get; } = new(AppPaths.RdpTransfersDirectory);

    /// <summary>Harbor's own Remote Desktop window that starts those transfers in the session (SPEC FR-65, ADR-0042).</summary>
    public IRdpTransferSessionHost RdpTransferSessions { get; } = new RdpTransferSessionHost();

    /// <summary>Harbor's own resizable Remote Desktop window for connections (SPEC FR-67, ADR-0045).</summary>
    public IRdpWindowHost RdpWindows { get; } = new RdpWindowHost();

    /// <summary>
    /// Connects the shares of <paramref name="job"/>'s paths as the account of its entry (the signed-in Windows user when
    /// the entry has no user name or is gone). The password is decrypted only for this call. SPEC FR-60, NFR-12
    /// </summary>
    public async Task ConnectSharesAsync(TransferJob job, CancellationToken cancellationToken)
    {
        string? userName = null;
        string? password = null;
        if (job.ConnectionId is { } id && (await Workspace.ListAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(e => e.Id == id) is { } entry)
        {
            var account = entry.FindAccount(job.AccountId);
            userName = entry.QualifiedUserNameFor(account);
            password = userName is null ? null : Workspace.RevealPassword(entry, account?.Id);
        }

        await Task.Run(() => _shares.Connect([job.SourcePath, job.DestinationPath], userName, password), cancellationToken).ConfigureAwait(false);
    }

    public static IIdentityProvider CreateIdentityProvider(HarborSettings settings, Func<nint> parentWindow) => settings.AuthMode switch
    {
        AuthMode.EntraId when !string.IsNullOrWhiteSpace(settings.EntraClientId) =>
            new EntraIdIdentityProvider(settings.EntraClientId, settings.EntraTenantId, parentWindow),
        AuthMode.Anonymous => new AnonymousIdentityProvider(settings.AnonymousName ?? ""), // SPEC FR-44
        _ => new WindowsIdentityProvider(),
    };

    public static async Task<AppHost> StartAsync(HarborSettings settings, Func<nint> parentWindow,
        Func<bool, string?> passphrasePrompt, CancellationToken cancellationToken = default)
    {
        var user = await CreateIdentityProvider(settings, parentWindow).SignInAsync(allowInteractive: true, cancellationToken)
            .ConfigureAwait(false);
        Log.Info($"Signed in as {user.UserName} via {user.Source}");

        var local = DpapiKeyProtector.UserAndMachine;
        var passphrase = new PassphraseKeyProtector(() => passphrasePrompt(false));
        var newSharedPassphrase = new PassphraseKeyProtector(() => passphrasePrompt(true));
        var dpapiNg = new DpapiNgKeyProtector(settings.RemoteKeyDescriptor);
        var signIn = new SignInKeyProtector(); // ADR-0016, ADR-0018
        var resolver = new KeyProtectorResolver([local, DpapiKeyProtector.User, passphrase, dpapiNg, signIn]);

        HarborWorkspace workspace;
        IPresenceStore? presenceStore = null;
        System.IO.Directory.CreateDirectory(AppPaths.DataDirectory);
        var remoteConnectionString = settings.StorageMode == StorageMode.Remote
            ? SettingsStore.GetRemoteConnectionString(settings)
            : null;

        if (remoteConnectionString is null)
        {
            var store = new SqlHarborStore(DatabaseProviders.Sqlite, SqliteProvider.ConnectionStringForFile(AppPaths.LocalDatabase));
            workspace = HarborWorkspace.CreateLocal(user, store, local, resolver);
        }
        else
        {
            var cache = new SqlHarborStore(DatabaseProviders.Sqlite,
                SqliteProvider.ConnectionStringForFile(AppPaths.CacheDatabase(settings.RemoteProvider, remoteConnectionString)));
            var remote = new SqlHarborStore(DatabaseProviders.Get(settings.RemoteProvider), remoteConnectionString);
            IKeyProtector forNewKey = settings.RemoteKeyScheme switch
            {
                PassphraseKeyProtector.SchemeName => newSharedPassphrase,
                DpapiNgKeyProtector.SchemeName => dpapiNg,
                _ => signIn,
            };
            // Entries kept on this PC only live in the local-mode vault file (SPEC FR-29, ADR-0038).
            var localVault = new SqlHarborStore(DatabaseProviders.Sqlite, SqliteProvider.ConnectionStringForFile(AppPaths.LocalDatabase));
            workspace = HarborWorkspace.CreateRemote(user, cache, remote, local, forNewKey, resolver, settings.RemoteAutoMigrate, localVault);
            workspace.ConvertRemoteKeyProtection = settings.RemoteKeyConvert;
            presenceStore = remote;
        }

        await workspace.OpenAsync(cancellationToken).ConfigureAwait(false);
        Log.Info($"Workspace open: {(workspace.IsRemote ? "remote" : "local")}, online={workspace.IsOnline}");
        if (workspace.LocalVaultError is { } vaultError)
        {
            Log.Error("This PC's local vault could not be opened; entries kept on this PC are unavailable", vaultError);
        }

        var presence = new SessionPresenceService(presenceStore, PresenceOptions.FromSettings(settings), Environment.MachineName,
            ex => Log.Error("Presence update failed", ex));
        var launcher = new MstscLauncher(AppPaths.TempDirectory, settings.KeepCredentialAfterLaunch,
            ex => Log.Error("RDP launch cleanup failed", ex));

        if (presence.IsShared)
        {
            _ = presence.PurgeAsync(CancellationToken.None);
        }

        CleanupStaleTempFiles();
        var host = new AppHost(settings, user, workspace, presence, launcher);
        host.Transfers.Start();
        return host;
    }

    /// <summary>Removes .rdp files left behind if the app was killed during a launch.</summary>
    private static void CleanupStaleTempFiles()
    {
        try
        {
            if (!System.IO.Directory.Exists(AppPaths.TempDirectory))
            {
                return;
            }

            var cutoff = DateTime.UtcNow.AddMinutes(-5);
            foreach (var file in System.IO.Directory.EnumerateFiles(AppPaths.TempDirectory, "*.rdp"))
            {
                if (System.IO.File.GetLastWriteTimeUtc(file) < cutoff)
                {
                    System.IO.File.Delete(file);
                }
            }

            // One folder per launch holds a file named after the entry (SPEC FR-71).
            foreach (var folder in System.IO.Directory.EnumerateDirectories(AppPaths.TempDirectory))
            {
                if (System.IO.Directory.GetLastWriteTimeUtc(folder) < cutoff
                    && System.IO.Directory.EnumerateFiles(folder).All(f => f.EndsWith(".rdp", StringComparison.OrdinalIgnoreCase)))
                {
                    System.IO.Directory.Delete(folder, recursive: true);
                }
            }
        }
        catch (System.IO.IOException)
        {
        }
    }

    /// <summary>Pauses a running transfer (it resumes from the journal later), closes the shares it opened and the workspace.</summary>
    public async ValueTask DisposeAsync()
    {
        await Transfers.DisposeAsync().ConfigureAwait(false);
        _shares.Dispose();
        Workspace.Dispose();
    }
}
