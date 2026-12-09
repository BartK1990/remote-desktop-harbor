using Harbor.App.Infrastructure;
using Harbor.App.ViewModels;
using Harbor.Core;
using Harbor.Core.Model;
using Harbor.Core.Services;
using Harbor.Core.Ssh;
using Harbor.Data.Providers;

namespace Harbor.App.Tests;

// SPEC FR-08, FR-45, FR-46, ADR-0027. Windows only (WPF, DPAPI).
public class DialogViewModelTests
{
    private sealed class NoDialogs : IDialogService
    {
        public bool EditEntry(EntryEditorViewModel editor) => false;
        public bool EditSettings(SettingsViewModel settings) => false;
        public bool EditSmartGroup(SmartGroupEditorViewModel editor) => false;
        public bool Confirm(string title, string message) => false;
        public bool ConfirmRisky(string title, string message, string confirmText) => false;
        public void ShowError(string title, string message) { }
        public string? PickRdpFile() => null;
        public string? PickPrivateKeyFile(string? current) => null;
        public string? PickExecutable(string? current) => null;
        public string? AskSshPrompt(string entryName, string prompt) => null;
        public string? PickRdmCsvFile() => null;
        public string? PickBackupFileToSave(string suggestedName) => null;
        public string? PickBackupFileToOpen() => null;
        public string? AskBackupPassphrase(bool isNew) => null;
        public string[]? PickFilesToUpload() => null;
        public string[]? PickFilesToDownload(string remoteFolder) => null;
        public string? PickFolder(string title, string? initialFolder) => null;
        public void ShowTransfers(TransfersViewModel transfers) { }
        public void ShowSftp(Func<ISftpDialogs, SftpViewModel> create) { }
    }

    private static EntryEditorViewModel Editor(ConnectionEntry entry, bool isNew = false) => new(entry, isNew, new NoDialogs(), []);

    // SPEC FR-29, ADR-0038: in shared-database mode a new entry can be kept on this PC only; offline it must be.
    [Fact]
    public void New_entries_can_be_kept_on_this_pc_and_must_be_while_offline()
    {
        var hidden = Editor(ConnectionEntry.CreateNew("srv"), isNew: true);
        Assert.False(hidden.ShowsStorage);
        Assert.False(hidden.BuildEntry().IsLocalOnly);

        var online = Editor(ConnectionEntry.CreateNew("srv"), isNew: true);
        online.OfferLocalStorage(sharedAvailable: true);
        Assert.True(online.CanChangeStorage);
        Assert.True(online.IsShared);
        online.IsLocalOnly = true;
        Assert.True(online.BuildEntry().IsLocalOnly);

        var offline = Editor(ConnectionEntry.CreateNew("srv"), isNew: true);
        offline.OfferLocalStorage(sharedAvailable: false);
        Assert.False(offline.CanChangeStorage);
        Assert.True(offline.BuildEntry().IsLocalOnly);

        // An existing entry keeps where it is stored; moving is a separate action.
        var existing = Editor(ConnectionEntry.CreateNew("srv") with { Version = 3, IsLocalOnly = true });
        existing.OfferLocalStorage(sharedAvailable: true);
        Assert.False(existing.CanChangeStorage);
        existing.IsShared = true;
        Assert.True(existing.BuildEntry().IsLocalOnly);
    }

    [Fact]
    public void Pasted_host_port_and_domain_user_are_split_on_save()
    {
        var editor = Editor(ConnectionEntry.CreateNew("srv"), isNew: true);
        editor.Host = " srv01.contoso.local:3390 ";
        editor.UserName = @"CONTOSO\jdoe";
        editor.AddAccountCommand.Execute(null);
        editor.Accounts[0].UserName = @"LAB\ops";

        Assert.True(editor.Validate());
        var entry = editor.BuildEntry();
        Assert.Equal(("srv01.contoso.local", 3390), (entry.Host, entry.Port));
        Assert.Equal(("CONTOSO", "jdoe"), (entry.Domain, entry.UserName));
        Assert.Equal(("LAB", "ops"), (entry.Accounts[0].Domain, entry.Accounts[0].UserName));
    }

    [Fact]
    public void A_typed_port_wins_over_a_different_port_in_the_host()
    {
        var editor = Editor(ConnectionEntry.CreateNew("srv"), isNew: true);
        editor.Host = "srv:3390";
        editor.Port = 4000;
        editor.Domain = "LAB";
        editor.UserName = @"CONTOSO\jdoe";

        editor.Validate();
        Assert.Equal("srv:3390", editor.Host);
        Assert.Equal(4000, editor.Port);
        Assert.Equal(@"CONTOSO\jdoe", editor.UserName); // a domain is already set
    }

    [Theory]
    [InlineData("", "srv", 3389, "General", "NameBox")]
    [InlineData("n", "", 3389, "General", "HostBox")]
    [InlineData("n", "srv", 0, "General", "PortBox")]
    public void A_failed_save_says_where_the_problem_is(string name, string host, int port, string tab, string field)
    {
        var editor = Editor(ConnectionEntry.CreateNew("srv"), isNew: true);
        editor.Name = name;
        editor.Host = host;
        editor.Port = port;

        Assert.False(editor.Validate());
        Assert.Equal((tab, field), editor.ErrorLocation);
    }

    // SPEC FR-78, ADR-0059: SSH has port 22, no domain, and its options live in the settings text.
    [Fact]
    public void Switching_to_ssh_swaps_the_default_port_only()
    {
        var editor = Editor(ConnectionEntry.CreateNew("srv"), isNew: true);
        Assert.Equal(3389, editor.Port);
        editor.IsSsh = true;
        Assert.Equal(22, editor.Port);
        editor.IsRdpConnection = true;
        Assert.Equal(3389, editor.Port);

        editor.IsSsh = true;
        editor.Port = 2222;
        editor.IsRdpConnection = true;
        Assert.Equal(2222, editor.Port); // not a default: kept
    }

    [Fact]
    public void Ssh_entries_keep_domain_user_names_and_write_only_ssh_lines()
    {
        var editor = Editor(ConnectionEntry.CreateNew("srv"), isNew: true);
        editor.IsSsh = true;
        editor.Host = "linux01:2200";
        editor.UserName = @"CONTOSO\jdoe";
        editor.SshAuthentication = SshAuthentication.PrivateKey;
        editor.SshKeyFile = @"C:\keys\id_ed25519";

        Assert.True(editor.Validate());
        var entry = editor.BuildEntry();
        Assert.Equal(EntryKind.Ssh, entry.Kind);
        Assert.Equal(("linux01", 2200), (entry.Host, entry.Port));
        Assert.Equal((null, @"CONTOSO\jdoe"), (entry.Domain, entry.UserName));
        Assert.Equal(new SshOptions(SshAuthentication.PrivateKey, @"C:\keys\id_ed25519"), SshOptions.Parse(entry.RdpSettings));
        Assert.DoesNotContain("screen mode", entry.RdpSettings, StringComparison.Ordinal);
        Assert.Null(editor.BuildPersonalRdp());

        var reopened = Editor(entry);
        Assert.True(reopened.IsSshKey);
        Assert.Equal(@"C:\keys\id_ed25519", reopened.SshKeyFile);
        Assert.Equal("Password (or key passphrase)", reopened.PasswordLabel);
    }

    [Fact]
    public void A_private_key_entry_needs_a_key_file()
    {
        var editor = Editor(ConnectionEntry.CreateNew("srv"), isNew: true);
        editor.IsSsh = true;
        editor.Host = "linux01";
        editor.IsSshKey = true;

        Assert.False(editor.Validate());
        Assert.Equal("Choose the private key file.", editor.Error);
        Assert.Equal(("SSH", "SshKeyFileBox"), editor.ErrorLocation);

        editor.IsSshAgent = true;
        Assert.True(editor.Validate());
    }

    [Fact]
    public void Stored_password_is_kept_replaced_or_removed_explicitly()
    {
        var editor = Editor(ConnectionEntry.CreateNew("srv") with { Host = "srv", PasswordCipher = [1] });
        Assert.True(editor.ShowStoredPassword);
        Assert.Equal(SecretUpdateMode.Keep, editor.BuildSecretUpdate().Mode);

        editor.ReplacePasswordCommand.Execute(null);
        editor.Password = "new";
        Assert.False(editor.ShowStoredPassword);
        Assert.Equal("new", editor.BuildSecretUpdate().Value);

        editor.RemovePasswordCommand.Execute(null);
        Assert.True(editor.PasswordRemovalPending);
        Assert.Equal(SecretUpdateMode.Clear, editor.BuildSecretUpdate().Mode);

        editor.KeepPasswordCommand.Execute(null);
        Assert.True(editor.ShowStoredPassword);
        Assert.Equal(SecretUpdateMode.Keep, editor.BuildSecretUpdate().Mode);
    }

    [Fact]
    public void Saving_only_a_new_theme_needs_no_restart()
    {
        var settings = new HarborSettings { StorageMode = StorageMode.Remote, RemoteKeyDescriptor = "SID=S-1-5-21-1" };
        SettingsStore.SetRemoteConnectionString(settings, "Server=sql01;Database=Harbor;Integrated Security=true");

        Assert.False(new SettingsViewModel(settings).Apply());

        var vm = new SettingsViewModel(settings) { Theme = AppTheme.Dark };
        Assert.False(vm.Apply());
        Assert.Equal(AppTheme.Dark, settings.Theme);

        Assert.True(new SettingsViewModel(settings) { DbName = "Other" }.Apply());
    }

    // SPEC FR-45, FR-79: the SSH client path is saved trimmed, empty = none, and needs a restart.
    [Fact]
    public void The_ssh_client_path_is_saved_trimmed_and_needs_a_restart()
    {
        var settings = new HarborSettings();
        Assert.True(new SettingsViewModel(settings) { SshClientPath = @"  C:\ssh\ssh.exe " }.Apply());
        Assert.Equal(@"C:\ssh\ssh.exe", settings.SshClientPath);
        Assert.True(new SettingsViewModel(settings) { SshClientPath = " " }.Apply());
        Assert.Null(settings.SshClientPath);
    }

    // SPEC FR-83, ADR-0060: Harbor's terminal is the default; the choice is saved and applies live (no restart).
    [Fact]
    public void The_ssh_terminal_choice_is_saved_and_needs_no_restart()
    {
        var settings = new HarborSettings();
        var vm = new SettingsViewModel(settings);
        Assert.True(vm.UseHarborTerminal);
        Assert.False(vm.UseOpenSsh);
        vm.UseOpenSsh = true;
        Assert.False(vm.Apply());
        Assert.Equal(SshTerminal.OpenSsh, settings.SshTerminal);
        Assert.False(new SettingsViewModel(settings).UseHarborTerminal);
        vm.UseHarborTerminal = true;
        Assert.False(vm.Apply());
        Assert.Equal(SshTerminal.Harbor, settings.SshTerminal);
    }

    [Fact]
    public void Connection_string_preview_masks_the_password()
    {
        var vm = new SettingsViewModel(new HarborSettings())
        {
            IsRemote = true,
            DbServer = "sql01",
            DbName = "Harbor",
            DbAuthentication = DatabaseAuthentication.SqlLogin,
            DbUserName = "harbor_user",
            DbPassword = "s3cret",
        };

        Assert.Contains("harbor_user", vm.ConnectionStringPreview, StringComparison.Ordinal);
        Assert.Contains(ConnectionStringMask.Mask, vm.ConnectionStringPreview, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cret", vm.ConnectionStringPreview, StringComparison.Ordinal);
    }
}
