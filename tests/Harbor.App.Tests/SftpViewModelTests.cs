using System.IO;
using Harbor.App.ViewModels;
using Harbor.Core.Ssh;
using Harbor.Core.Transfer;

namespace Harbor.App.Tests;

// SPEC FR-81, FR-82, ADR-0059: the SFTP explorer's view model over a fake remote file system.
public class SftpViewModelTests
{
    private sealed class FakeFs : IRemoteFileSystem, IDisposable
    {
        public Dictionary<string, RemoteItem> Items { get; } = new();
        public List<string> Deleted { get; } = [];
        public bool FailListWithIo { get; set; }
        public int Reconnects { get; private set; }
        public bool Disposed { get; private set; }

        public FakeFs Add(string path, bool dir = false, bool link = false)
        {
            Items[path] = new RemoteItem(RemotePath.Name(path), path, dir, link, 10, DateTime.UtcNow, dir ? "drwxr-xr-x" : "-rw-r--r--");
            return this;
        }

        public Task<RemoteItem?> StatAsync(string path, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(path));

        public Task<IReadOnlyList<RemoteItem>> ListAsync(string path, CancellationToken ct)
        {
            if (FailListWithIo) throw new IOException("connection lost");
            IReadOnlyList<RemoteItem> list = Items.Values.Where(i => RemotePath.Parent(i.FullPath) == path && i.FullPath != path).ToList();
            return Task.FromResult(list);
        }

        public Task<Stream> OpenReadAsync(string path, long offset, CancellationToken ct) => throw new NotSupportedException();
        public Task<Stream> OpenAppendAsync(string path, CancellationToken ct) => throw new NotSupportedException();
        public Task CreateDirectoryAsync(string path, CancellationToken ct) => Task.FromResult(Add(path, dir: true));

        public Task RenameAsync(string from, string to, bool overwrite, CancellationToken ct)
        {
            Items.Remove(from, out var item);
            Items[to] = item! with { Name = RemotePath.Name(to), FullPath = to };
            return Task.CompletedTask;
        }

        public Task DeleteFileAsync(string path, CancellationToken ct)
        {
            Deleted.Add(path);
            Items.Remove(path);
            return Task.CompletedTask;
        }

        public Task DeleteDirectoryAsync(string path, CancellationToken ct)
        {
            Deleted.Add(path);
            Items.Remove(path);
            return Task.CompletedTask;
        }

        public Task ReconnectAsync(CancellationToken ct)
        {
            Reconnects++;
            FailListWithIo = false;
            return Task.CompletedTask;
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class Dialogs : ISftpDialogs
    {
        public string? Name { get; set; }
        public bool Confirm { get; set; } = true;
        public List<string> Errors { get; } = [];
        public string[]? PickFilesToUpload() => null;
        public string? PickFolder(string title, string? initial) => null;
        public string? AskName(string title, string label, string initial) => Name;
        public bool ConfirmRisky(string title, string message, string confirmText) => Confirm;
        public void ShowError(string title, string message) => Errors.Add(message);
        public List<(string Path, bool Select)> Shown { get; } = [];
        public void ShowInExplorer(string path, bool selectFile) => Shown.Add((path, selectFile));
    }

    private static (SftpViewModel Vm, FakeFs Fs, Dialogs Dialogs) Create(Action<FakeFs>? setup = null)
    {
        var fs = new FakeFs().Add("/home", dir: true).Add("/home/u", dir: true);
        setup?.Invoke(fs);
        var dialogs = new Dialogs();
        var vm = new SftpViewModel("host", _ => Task.FromResult<(IRemoteFileSystem, string)>((fs, "/home/u")), dialogs, ExistingFiles.Fail, _ => { });
        return (vm, fs, dialogs);
    }

    [Fact]
    public async Task Open_lists_home_with_folders_first()
    {
        var (vm, _, _) = Create(fs => fs.Add("/home/u/b.txt").Add("/home/u/A.txt").Add("/home/u/zdir", dir: true));
        await vm.OpenAsync();

        Assert.Equal(SftpViewState.Ready, vm.State);
        Assert.Equal("/home/u", vm.CurrentPath);
        Assert.Equal(["zdir", "A.txt", "b.txt"], vm.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Up_goes_to_the_parent_folder()
    {
        var (vm, _, _) = Create();
        await vm.OpenAsync();
        await vm.UpCommand.ExecuteAsync(null);

        Assert.Equal("/home", vm.CurrentPath);
    }

    [Fact]
    public async Task An_io_error_while_browsing_shows_reconnect_and_reconnect_lists_again()
    {
        var (vm, fs, _) = Create();
        await vm.OpenAsync();
        fs.FailListWithIo = true;
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(SftpViewState.Error, vm.State);

        await vm.ReconnectCommand.ExecuteAsync(null);

        Assert.Equal(1, fs.Reconnects);
        Assert.Equal(SftpViewState.Ready, vm.State);
    }

    [Fact]
    public async Task Delete_removes_folders_with_their_contents_and_deletes_links_without_following_them()
    {
        var (vm, fs, _) = Create(f => f.Add("/home/u/d", dir: true).Add("/home/u/d/f").Add("/home/u/d/link", dir: true, link: true));
        await vm.OpenAsync();
        vm.SetSelection(vm.Items.Where(i => i.Name == "d"));

        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Contains("/home/u/d/link", fs.Deleted);
        Assert.Contains("/home/u/d", fs.Deleted);
        Assert.Empty(vm.Items);
    }

    [Fact]
    public async Task Delete_declined_changes_nothing()
    {
        var (vm, fs, dialogs) = Create(f => f.Add("/home/u/f"));
        dialogs.Confirm = false;
        await vm.OpenAsync();
        vm.SetSelection(vm.Items);

        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Empty(fs.Deleted);
    }

    [Fact]
    public async Task Rename_refuses_a_name_with_a_slash()
    {
        var (vm, fs, dialogs) = Create(f => f.Add("/home/u/f"));
        dialogs.Name = "a/b";
        await vm.OpenAsync();
        vm.SetSelection(vm.Items);

        await vm.RenameCommand.ExecuteAsync(null);

        Assert.Single(dialogs.Errors);
        Assert.True(fs.Items.ContainsKey("/home/u/f"));
    }

    [Fact]
    public async Task Rename_and_new_folder_change_the_listing()
    {
        var (vm, _, dialogs) = Create(f => f.Add("/home/u/f"));
        await vm.OpenAsync();
        vm.SetSelection(vm.Items);
        dialogs.Name = "g";
        await vm.RenameCommand.ExecuteAsync(null);
        dialogs.Name = "new";
        await vm.NewFolderCommand.ExecuteAsync(null);

        Assert.Equal(["new", "g"], vm.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Dispose_disposes_the_file_system()
    {
        var (vm, fs, _) = Create();
        await vm.OpenAsync();
        await vm.DisposeAsync();

        Assert.True(fs.Disposed);
    }

    private static SftpCopyViewModel Copy(SftpDirection direction, string localPath) =>
        new(new SftpCopyJob { Direction = direction, LocalPath = localPath, RemotePath = "/home/u/" + Path.GetFileName(localPath), DisplayName = Path.GetFileName(localPath) },
            ExistingFiles.Fail, CancellationToken.None);

    // SPEC FR-82: right-click a copy → Open location in File Explorer.
    [Fact]
    public void Open_location_selects_the_local_file_or_its_partial_file_or_opens_the_folder()
    {
        var folder = Directory.CreateTempSubdirectory("harbor-sftp-").FullName;
        try
        {
            var (vm, _, dialogs) = Create();
            Assert.False(vm.ShowCopyInExplorerCommand.CanExecute(null));

            var done = Path.Combine(folder, "done.txt");
            File.WriteAllText(done, "x");
            vm.SelectedCopy = Copy(SftpDirection.Download, done);
            Assert.True(vm.ShowCopyInExplorerCommand.CanExecute(null));
            vm.ShowCopyInExplorerCommand.Execute(null);

            var running = Path.Combine(folder, "running.bin");
            File.WriteAllText(running + RemotePath.PartialSuffix, "x");
            vm.SelectedCopy = Copy(SftpDirection.Download, running);
            vm.ShowCopyInExplorerCommand.Execute(null);

            vm.SelectedCopy = Copy(SftpDirection.Upload, Path.Combine(folder, "gone.txt"));
            vm.ShowCopyInExplorerCommand.Execute(null);

            Assert.Equal([(done, true), (running + RemotePath.PartialSuffix, true), (folder, false)], dialogs.Shown);

            vm.SelectedCopy = Copy(SftpDirection.Upload, Path.Combine(folder, "missing", "a.txt"));
            vm.ShowCopyInExplorerCommand.Execute(null);
            Assert.Single(dialogs.Errors);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // SPEC FR-84: one item size shared by every explorer window, remembered on each change.
    [Fact]
    public void Item_size_is_shared_and_remembered()
    {
        var saved = new List<double>();
        var zoom = new SftpListZoomViewModel(0.8, saved.Add);
        var dialogs = new Dialogs();
        var fs = new FakeFs();
        var a = new SftpViewModel("a", _ => Task.FromResult<(IRemoteFileSystem, string)>((fs, "/")), dialogs, ExistingFiles.Fail, _ => { }, listZoom: zoom);
        var b = new SftpViewModel("b", _ => Task.FromResult<(IRemoteFileSystem, string)>((fs, "/")), dialogs, ExistingFiles.Fail, _ => { }, listZoom: zoom);

        a.ListZoom.ZoomOutCommand.Execute(null);
        a.ListZoom.ZoomOutCommand.Execute(null);
        Assert.False(b.ListZoom.ZoomOutCommand.CanExecute(null));
        Assert.Equal("70%", b.ListZoom.ZoomText);

        b.ListZoom.ResetZoomCommand.Execute(null);
        Assert.Equal(1.0, a.ListZoom.Zoom);
        Assert.Equal([0.7, 1.0], saved);
    }
}
