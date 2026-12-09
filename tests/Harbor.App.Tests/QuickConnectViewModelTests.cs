using Harbor.App.ViewModels;
using Harbor.Core;
using Harbor.Core.Model;

namespace Harbor.App.Tests;

// SPEC FR-48, FR-49, FR-50, ADR-0028. Windows only (WPF).
public class QuickConnectViewModelTests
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

    private static readonly ConnectionAccount Ops = ConnectionAccount.CreateNew("ops");

    private static MainViewModel CreateMain(out EntryViewModel app01, out EntryViewModel sql01)
    {
        var vm = new MainViewModel(new HarborSettings(), new NoDialogs());
        app01 = new EntryViewModel(ConnectionEntry.CreateNew("APP01") with
        {
            Folder = "Production/Web", Host = "srv-app01", Domain = "CONTOSO", UserName = "svc", Accounts = [Ops],
        });
        sql01 = new EntryViewModel(ConnectionEntry.CreateNew("SQL01") with { Folder = "Staging", Host = "sql01.contoso.local" });
        vm.Entries.Add(app01);
        vm.Entries.Add(sql01);
        return vm;
    }

    [Fact]
    public void Palette_lists_entries_and_their_accounts_and_reveals_the_chosen_account()
    {
        var vm = CreateMain(out var app01, out _);
        vm.OpenQuickConnectCommand.Execute(null);
        vm.QuickQuery = "ops";

        var result = Assert.Single(vm.QuickResults);
        Assert.Same(app01, result.Entry);
        Assert.Equal(@"CONTOSO\ops", result.User);

        vm.QuickConnectRevealCommand.Execute(null);
        Assert.False(vm.IsQuickConnectOpen);
        Assert.Equal(@"CONTOSO\ops", vm.SelectedAccount!.QualifiedUserName);
        Assert.Same(app01, vm.Selected);
    }

    [Fact]
    public void Palette_searches_folders_and_hosts()
    {
        var vm = CreateMain(out _, out var sql01);
        vm.QuickQuery = "staging contoso";
        Assert.Same(sql01, Assert.Single(vm.QuickResults).Entry);
    }

    [Fact]
    public void Tree_filter_shows_only_pinned_entries_and_entries_get_their_environment()
    {
        var vm = CreateMain(out var app01, out var sql01);
        app01.IsPinned = true;

        vm.TreeFilter = TreeFilter.Pinned;
        var folder = Assert.IsType<FolderViewModel>(Assert.Single(vm.Tree));
        Assert.Equal(EnvironmentKind.Production, folder.Environment);
        Assert.Equal("PROD", app01.EnvironmentLabel);
        Assert.Equal("STG", sql01.EnvironmentLabel);

        vm.TreeFilter = TreeFilter.All;
        Assert.Equal(2, vm.Tree.Count);
    }

    // SPEC FR-50: clicking the active filter chip again goes back to All.
    [Fact]
    public void Clicking_the_active_filter_again_shows_all_entries()
    {
        var vm = CreateMain(out _, out _);

        vm.ToggleTreeFilterCommand.Execute(TreeFilter.Pinned);
        Assert.Equal(TreeFilter.Pinned, vm.TreeFilter);
        vm.ToggleTreeFilterCommand.Execute(TreeFilter.Recent);
        Assert.Equal(TreeFilter.Recent, vm.TreeFilter);
        vm.ToggleTreeFilterCommand.Execute(TreeFilter.Recent);
        Assert.Equal(TreeFilter.All, vm.TreeFilter);
        vm.ToggleTreeFilterCommand.Execute(TreeFilter.All);
        Assert.Equal(TreeFilter.All, vm.TreeFilter);
    }

    // SPEC FR-29, FR-50
    [Fact]
    public void Tree_filter_shows_only_entries_kept_on_this_pc_and_resets_when_they_are_unavailable()
    {
        var vm = CreateMain(out _, out _);
        var lab = new EntryViewModel(ConnectionEntry.CreateNew("LAB01") with { Host = "lab01", IsLocalOnly = true });
        vm.Entries.Add(lab);
        vm.SupportsLocalEntries = true;

        vm.TreeFilter = TreeFilter.ThisPc;
        Assert.Same(lab, Assert.Single(vm.Tree));

        vm.SupportsLocalEntries = false; // e.g. the local vault cannot be opened: the chip is hidden
        Assert.Equal(TreeFilter.All, vm.TreeFilter);
        Assert.Equal(3, vm.Tree.Count);
    }

    // SPEC FR-69, ADR-0048: never on the whole, unfiltered catalog
    [Fact]
    public void Delete_shown_entries_needs_a_search_or_filter_that_shows_something()
    {
        var vm = CreateMain(out var app01, out _);
        vm.IsReady = true;
        vm.TreeFilter = TreeFilter.Pinned; // rebuilds the tree: nothing pinned yet
        Assert.False(vm.DeleteShownCommand.CanExecute(null));

        app01.IsPinned = true;
        vm.TreeFilter = TreeFilter.All;
        Assert.False(vm.DeleteShownCommand.CanExecute(null));

        vm.TreeFilter = TreeFilter.Pinned;
        Assert.True(vm.DeleteShownCommand.CanExecute(null));

        vm.TreeFilter = TreeFilter.All;
        vm.SearchText = "sql01";
        Assert.True(vm.DeleteShownCommand.CanExecute(null));
    }

    // SPEC FR-69, ADR-0049: with a shared database only entries kept on this PC can be deleted this way
    [Fact]
    public void Delete_shown_entries_in_shared_mode_needs_an_entry_kept_on_this_pc()
    {
        var vm = CreateMain(out _, out _);
        vm.IsReady = true;
        vm.IsRemote = true;
        vm.SearchText = "01"; // shows APP01 and SQL01, both shared
        Assert.False(vm.DeleteShownCommand.CanExecute(null));

        vm.Entries.Add(new EntryViewModel(ConnectionEntry.CreateNew("LAB01") with { Host = "lab01", IsLocalOnly = true }));
        vm.SearchText = "";
        vm.SearchText = "01";
        Assert.True(vm.DeleteShownCommand.CanExecute(null));
    }
}
