using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Channels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Harbor.App.Controls;
using Harbor.Core.Ssh;
using Harbor.Core.Transfer;

namespace Harbor.App.ViewModels;

/// <summary>The dialogs the SFTP explorer needs; implemented over the app's own windows. SPEC FR-81, FR-53</summary>
public interface ISftpDialogs
{
    string[]? PickFilesToUpload();
    string? PickFolder(string title, string? initial);

    /// <summary>A name for a new folder or a rename; <c>null</c> when cancelled.</summary>
    string? AskName(string title, string label, string initial);

    /// <summary>A risky confirmation: Cancel is the default (SPEC FR-53).</summary>
    bool ConfirmRisky(string title, string message, string confirmText);

    void ShowError(string title, string message);

    /// <summary>Opens File Explorer at <paramref name="path"/>: the file selected, or the folder itself (SPEC FR-82).</summary>
    void ShowInExplorer(string path, bool selectFile);
}

public enum SftpViewState
{
    Connecting,
    Ready,
    Error,
}

/// <summary>A row of the explorer's list. SPEC FR-81</summary>
public sealed class SftpItemViewModel(RemoteItem item)
{
    public RemoteItem Item { get; } = item;
    public string Name => Item.Name;
    public bool IsDirectory => Item.IsDirectory;
    public SymbolKind Icon => Item.IsDirectory ? SymbolKind.Folder : SymbolKind.Copy;
    public string SizeText => Item.IsDirectory ? "" : TransferText.Size(Item.Length);
    public string ModifiedText => Item.LastWriteUtc == default ? "" : Item.LastWriteUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
    public string Permissions => Item.Permissions;
}

/// <summary>A row of the copy list: one file. SPEC FR-82</summary>
public sealed partial class SftpCopyViewModel : ObservableObject
{
    private static readonly TimeSpan SpeedAfter = TimeSpan.FromSeconds(2);

    internal SftpCopyViewModel(SftpCopyJob job, ExistingFiles existing, CancellationToken lifetime)
    {
        Job = job;
        Existing = existing;
        Cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        Destination = job.Direction == SftpDirection.Upload ? RemotePath.Parent(job.RemotePath) : Path.GetDirectoryName(job.LocalPath) ?? "";
        Icon = job.Direction == SftpDirection.Upload ? SymbolKind.ArrowUp : SymbolKind.ArrowDown;
        Length = job.Length;
        Apply(SftpCopyState.Queued, 0, null, null);
    }

    internal SftpCopyJob Job { get; }
    internal ExistingFiles Existing { get; }
    internal CancellationTokenSource Cts { get; }
    public string DisplayName => Job.DisplayName;

    /// <summary>The file on this PC: the source of an upload, the destination of a download.</summary>
    public string LocalFile => Job.LocalPath;
    public string Destination { get; }
    public SymbolKind Icon { get; }
    public long Length { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsActive), nameof(IsDone), nameof(StateText))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private SftpCopyState _state;

    [ObservableProperty]
    private string _progressText = "";

    [ObservableProperty]
    private string _speedText = "";

    private string? _error;
    private long _bytesDone;
    private DateTimeOffset? _started;

    /// <summary>Waiting, copying or retrying.</summary>
    public bool IsActive => State is SftpCopyState.Queued or SftpCopyState.Copying or SftpCopyState.Retrying;

    public bool IsDone => !IsActive;

    public string StateText => State switch
    {
        SftpCopyState.Queued => "Waiting",
        SftpCopyState.Copying => "Copying",
        SftpCopyState.Retrying => "Reconnecting…",
        SftpCopyState.Completed => "Done",
        SftpCopyState.Skipped => "Skipped",
        SftpCopyState.Cancelled => "Cancelled",
        SftpCopyState.Failed => string.IsNullOrEmpty(_error) ? "Failed" : "Failed: " + _error,
        _ => "",
    };

    /// <summary>Takes over what the copier reported (a snapshot taken on its thread; the job itself is the copier's).</summary>
    internal void Apply(SftpCopyState state, long bytesDone, string? error, DateTimeOffset? started)
    {
        _error = error;
        _bytesDone = bytesDone;
        _started ??= started;
        var percent = Length > 0 ? Math.Min(100, (int)(bytesDone * 100 / Length)) : (state == SftpCopyState.Completed ? 100 : 0);
        ProgressText = string.Create(CultureInfo.CurrentCulture, $"{TransferText.Size(bytesDone)} of {TransferText.Size(Length)} ({percent}%)");
        SpeedText = "";
        if (state == SftpCopyState.Copying && _started is { } begun)
        {
            var elapsed = DateTimeOffset.UtcNow - begun;
            if (elapsed >= SpeedAfter) SpeedText = TransferText.Speed(bytesDone / elapsed.TotalSeconds);
        }

        if (State == state) OnPropertyChanged(nameof(StateText));
        State = state;
    }

    [RelayCommand(CanExecute = nameof(IsActive))]
    private void Cancel()
    {
        Cts.Cancel();
        // A queued file never reaches the copier; a running one reports Cancelled itself after deleting its partial file.
        if (State == SftpCopyState.Queued) Apply(SftpCopyState.Cancelled, _bytesDone, null, null);
    }
}

/// <summary>
/// The SFTP file explorer of one entry and account: browse, upload, download, create, rename and delete, with the list
/// of copies (one at a time, in order). Remote work is awaited; <paramref name="onUi"/> marshals changes made from the
/// copy loop to the UI thread. SPEC FR-81, FR-82, FR-64, ADR-0059
/// </summary>
public sealed partial class SftpViewModel : ObservableObject, IAsyncDisposable
{
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan RefreshDelay = TimeSpan.FromMilliseconds(500);

    private readonly Func<CancellationToken, Task<(IRemoteFileSystem Fs, string Home)>> _connect;
    private readonly ISftpDialogs _dialogs;
    private readonly Action<ExistingFiles> _remember;
    private readonly Func<Action, Task> _onUi;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Channel<SftpCopyViewModel> _queue = Channel.CreateUnbounded<SftpCopyViewModel>();
    private IRemoteFileSystem? _fs;
    private SftpCopier? _copier;
    private Task? _loop;
    private string _folder = "";
    private string _home = "/";
    private string? _lastDownloadFolder;
    private int _listVersion;
    private CancellationTokenSource? _refreshDebounce;
    private List<SftpItemViewModel> _selection = [];
    private bool _disposed;

    public SftpViewModel(string title,
        Func<CancellationToken, Task<(IRemoteFileSystem Fs, string Home)>> connect,
        ISftpDialogs dialogs,
        ExistingFiles existingFiles, Action<ExistingFiles> rememberExistingFiles,
        Func<Action, Task>? onUi = null, SftpListZoomViewModel? listZoom = null)
    {
        Title = title;
        ListZoom = listZoom ?? new SftpListZoomViewModel(Core.Model.SftpListZoom.Default);
        _connect = connect;
        _dialogs = dialogs;
        _existingFiles = existingFiles;
        _remember = rememberExistingFiles;
        _onUi = onUi ?? (a => { a(); return Task.CompletedTask; });
    }

    public string Title { get; }

    /// <summary>Size of the lists, shared by every explorer window (SPEC FR-84).</summary>
    public SftpListZoomViewModel ListZoom { get; }
    public ObservableCollection<SftpItemViewModel> Items { get; } = [];
    public ObservableCollection<SftpCopyViewModel> Copies { get; } = [];
    public IReadOnlyList<ExistingFiles> ExistingFilesOptions { get; } = [ExistingFiles.Fail, ExistingFiles.Skip, ExistingFiles.Replace];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConnecting), nameof(IsReady), nameof(IsError))]
    [NotifyCanExecuteChangedFor(nameof(UpCommand), nameof(HomeCommand), nameof(RefreshCommand), nameof(GoToCommand), nameof(OpenSelectedCommand),
        nameof(UploadFilesCommand), nameof(UploadFolderCommand), nameof(DownloadCommand), nameof(NewFolderCommand), nameof(RenameCommand), nameof(DeleteCommand))]
    private SftpViewState _state = SftpViewState.Connecting;

    /// <summary>The path box; Enter goes there (<see cref="GoToCommand"/>).</summary>
    [ObservableProperty]
    private string _currentPath = "";

    [ObservableProperty]
    private string _errorMessage = "";

    [ObservableProperty]
    private string _statusText = "";

    [ObservableProperty]
    private bool _hasActiveCopies;

    [ObservableProperty]
    private ExistingFiles _existingFiles;

    /// <summary>The copy the copy list's menu acts on (SPEC FR-82).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowCopyInExplorerCommand))]
    private SftpCopyViewModel? _selectedCopy;

    public bool IsConnecting => State == SftpViewState.Connecting;
    public bool IsReady => State == SftpViewState.Ready;
    public bool IsError => State == SftpViewState.Error;

    /// <summary>The folder shown.</summary>
    public string Folder => _folder;

    partial void OnExistingFilesChanged(ExistingFiles value) => _remember(value);

    /// <summary>The view tells which rows are selected.</summary>
    public void SetSelection(IEnumerable<SftpItemViewModel> selected)
    {
        _selection = selected.ToList();
        DownloadCommand.NotifyCanExecuteChanged();
        RenameCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        OpenSelectedCommand.NotifyCanExecuteChanged();
    }

    private Task Ui(Action a) => _onUi(a);

    // ---- the copy list's menu (SPEC FR-82) -----------------------------------------------------------------------

    private bool HasSelectedCopy() => SelectedCopy is not null;

    /// <summary>
    /// Shows the local file of the selected copy in File Explorer: the file downloaded (or its partial file while it is
    /// being copied) or the file uploaded, selected; its folder when the file is not there (any more).
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasSelectedCopy))]
    private void ShowCopyInExplorer()
    {
        if (SelectedCopy is not { } copy) return;
        var file = copy.LocalFile;
        if (File.Exists(file))
        {
            _dialogs.ShowInExplorer(file, selectFile: true);
            return;
        }

        var partial = file + RemotePath.PartialSuffix;
        if (copy.Job.Direction == SftpDirection.Download && File.Exists(partial))
        {
            _dialogs.ShowInExplorer(partial, selectFile: true);
            return;
        }

        var folder = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) _dialogs.ShowInExplorer(folder, selectFile: false);
        else _dialogs.ShowError("Folder not found", $"{folder ?? file} does not exist any more.");
    }

    // ---- connecting and browsing -------------------------------------------------------------------------------

    /// <summary>Connects and lists the home folder.</summary>
    public async Task OpenAsync()
    {
        State = SftpViewState.Connecting;
        StatusText = "Connecting…";
        try
        {
            var (fs, home) = await _connect(_lifetime.Token);
            if (_disposed)
            {
                await DisposeFileSystemAsync(fs);
                return;
            }

            _fs = fs;
            _copier = new SftpCopier(fs);
            _home = string.IsNullOrEmpty(home) ? "/" : home;
            await ListAsync(_home, fatal: true);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Fail(ex.Message);
        }
    }

    [RelayCommand]
    private async Task ReconnectAsync()
    {
        State = SftpViewState.Connecting;
        StatusText = "Connecting…";
        try
        {
            if (_fs is null) await OpenAsync();
            else
            {
                await _fs.ReconnectAsync(_lifetime.Token);
                await ListAsync(_folder.Length > 0 ? _folder : _home, fatal: true);
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Fail(ex.Message);
        }
    }

    private void Fail(string message)
    {
        ErrorMessage = message;
        StatusText = message;
        State = SftpViewState.Error;
    }

    private string Resolve(string path)
    {
        var p = path.Trim();
        if (p.Length == 0) return _folder;
        if (p == "~") return _home;
        if (p.StartsWith("~/", StringComparison.Ordinal)) p = RemotePath.Combine(_home, p[2..]);
        else if (p[0] != '/') p = RemotePath.Combine(_folder, p);
        return RemotePath.Normalize(p);
    }

    /// <summary>Lists <paramref name="path"/> and shows it. A connection problem (<see cref="IOException"/>) puts the window in the Error state.</summary>
    private async Task<bool> ListAsync(string path, bool fatal = false)
    {
        var fs = _fs;
        if (fs is null) return false;
        var version = ++_listVersion;
        try
        {
            var found = await fs.ListAsync(path, _lifetime.Token);
            if (version != _listVersion || _disposed) return false;
            var rows = found
                .OrderByDescending(i => i.IsDirectory)
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .Select(i => new SftpItemViewModel(i))
                .ToList();
            _folder = path;
            CurrentPath = path;
            Items.Clear();
            foreach (var row in rows) Items.Add(row);
            SetSelection([]);
            ErrorMessage = "";
            State = SftpViewState.Ready;
            StatusText = string.Create(CultureInfo.CurrentCulture, $"{rows.Count} items · {path}");
            return true;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            return false;
        }
        catch (IOException ex)
        {
            if (version == _listVersion) Fail(ex.Message);
            return false;
        }
        catch (Exception ex)
        {
            if (version != _listVersion) return false;
            if (fatal || _folder.Length == 0) Fail(ex.Message);
            else
            {
                CurrentPath = _folder;
                StatusText = $"Cannot open {path}: {ex.Message}";
            }

            return false;
        }
    }

    private Task<bool> NavigateAsync(string path) => ListAsync(Resolve(path));

    [RelayCommand(CanExecute = nameof(IsReady))]
    private async Task GoToAsync() => await NavigateAsync(CurrentPath);

    [RelayCommand(CanExecute = nameof(IsReady))]
    private async Task UpAsync() => await NavigateAsync(RemotePath.Parent(_folder));

    [RelayCommand(CanExecute = nameof(IsReady))]
    private async Task HomeAsync() => await NavigateAsync(_home);

    [RelayCommand(CanExecute = nameof(IsReady))]
    private async Task RefreshAsync() => await ListAsync(_folder.Length > 0 ? _folder : _home);

    /// <summary>Enter or double-click: a folder is opened, a file does nothing.</summary>
    [RelayCommand(CanExecute = nameof(IsReady))]
    private async Task OpenSelectedAsync()
    {
        if (_selection.Count != 1) return;
        var item = _selection[0].Item;
        if (item.IsDirectory) await ListAsync(item.FullPath);
        else if (item.IsSymbolicLink && _fs is { } fs)
        {
            try
            {
                if (await fs.StatAsync(item.FullPath, _lifetime.Token) is { IsDirectory: true }) await ListAsync(item.FullPath);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                StatusText = ex.Message;
            }
        }
    }

    // ---- changing the server -----------------------------------------------------------------------------------

    private static bool IsValidName(string name) => name.Length > 0 && name != "." && name != ".." && !name.Contains('/');

    [RelayCommand(CanExecute = nameof(IsReady))]
    private async Task NewFolderAsync()
    {
        if (_fs is not { } fs) return;
        var name = _dialogs.AskName("New folder", "Folder name", "New folder")?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (!IsValidName(name))
        {
            _dialogs.ShowError("New folder", "A folder name cannot contain '/'.");
            return;
        }

        try
        {
            await fs.CreateDirectoryAsync(RemotePath.Combine(_folder, name), _lifetime.Token);
            StatusText = $"Created {name}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = $"Could not create {name}: {ex.Message}";
            _dialogs.ShowError("New folder", $"Could not create {name}.\n\n{ex.Message}");
        }

        await RefreshKeepingStatusAsync();
    }

    [RelayCommand(CanExecute = nameof(CanRename))]
    private async Task RenameAsync()
    {
        if (_fs is not { } fs || _selection.Count != 1) return;
        var item = _selection[0].Item;
        var name = _dialogs.AskName("Rename", "New name", item.Name)?.Trim();
        if (string.IsNullOrEmpty(name) || name == item.Name) return;
        if (!IsValidName(name))
        {
            _dialogs.ShowError("Rename", "A name cannot contain '/'.");
            return;
        }

        try
        {
            await fs.RenameAsync(item.FullPath, RemotePath.Combine(_folder, name), overwrite: false, _lifetime.Token);
            StatusText = $"Renamed {item.Name} to {name}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = $"Could not rename {item.Name}: {ex.Message}";
            _dialogs.ShowError("Rename", $"Could not rename {item.Name}.\n\n{ex.Message}");
        }

        await RefreshKeepingStatusAsync();
    }

    private bool CanRename() => IsReady && _selection.Count == 1;
    private bool CanUseSelection() => IsReady && _selection.Count > 0;

    [RelayCommand(CanExecute = nameof(CanUseSelection))]
    private async Task DeleteAsync()
    {
        if (_fs is not { } fs || _selection.Count == 0) return;
        var items = _selection.Select(s => s.Item).ToList();
        var folders = items.Count(i => i.IsDirectory && !i.IsSymbolicLink);
        var what = items.Count == 1 ? $"\"{items[0].Name}\"" : $"{items.Count} items";
        var message = folders > 0
            ? $"Delete {what} from the server? Folders are deleted with their contents. This cannot be undone."
            : $"Delete {what} from the server? This cannot be undone.";
        if (!_dialogs.ConfirmRisky("Delete", message, "Delete")) return;

        StatusText = "Deleting…";
        try
        {
            foreach (var item in items) await DeleteTreeAsync(fs, item, _lifetime.Token);
            StatusText = $"Deleted {what}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = $"Could not delete: {ex.Message}";
            _dialogs.ShowError("Delete", $"Could not delete everything.\n\n{ex.Message}");
        }

        await RefreshKeepingStatusAsync();
    }

    /// <summary>Deletes a file, or a folder with its contents; a symbolic link is deleted, never followed.</summary>
    private static async Task DeleteTreeAsync(IRemoteFileSystem fs, RemoteItem item, CancellationToken ct)
    {
        if (!item.IsDirectory || item.IsSymbolicLink)
        {
            await fs.DeleteFileAsync(item.FullPath, ct);
            return;
        }

        foreach (var child in await fs.ListAsync(item.FullPath, ct)) await DeleteTreeAsync(fs, child, ct);
        await fs.DeleteDirectoryAsync(item.FullPath, ct);
    }

    /// <summary>Lists the folder again but keeps the status line of the operation that just ran.</summary>
    private async Task RefreshKeepingStatusAsync()
    {
        var status = StatusText;
        if (await ListAsync(_folder) && status.Length > 0) StatusText = status + string.Create(CultureInfo.CurrentCulture, $" · {Items.Count} items");
    }

    // ---- copying -----------------------------------------------------------------------------------------------

    [RelayCommand(CanExecute = nameof(IsReady))]
    private Task UploadFilesAsync()
    {
        var paths = _dialogs.PickFilesToUpload();
        return paths is { Length: > 0 } ? UploadAsync(paths) : Task.CompletedTask;
    }

    [RelayCommand(CanExecute = nameof(IsReady))]
    private Task UploadFolderAsync()
    {
        var folder = _dialogs.PickFolder("Folder to upload", null);
        return string.IsNullOrEmpty(folder) ? Task.CompletedTask : UploadAsync([folder]);
    }

    /// <summary>Uploads files and folders (also what is dropped on the list) into the folder shown.</summary>
    public async Task UploadAsync(IEnumerable<string> localPaths)
    {
        if (_copier is not { } copier || State != SftpViewState.Ready) return;
        var paths = localPaths.ToList();
        var target = _folder;
        try
        {
            StatusText = "Preparing the upload…";
            var jobs = await Task.Run(() => copier.PlanUploadAsync(paths, target, _lifetime.Token));
            Enqueue(jobs, _ => ExistingFiles);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = $"Upload failed: {ex.Message}";
            _dialogs.ShowError("Upload", ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseSelection))]
    private async Task DownloadAsync()
    {
        if (_copier is not { } copier || _selection.Count == 0) return;
        var items = _selection.Select(s => s.Item).ToList();
        var folder = _dialogs.PickFolder("Download to", _lastDownloadFolder);
        if (string.IsNullOrEmpty(folder)) return;
        _lastDownloadFolder = folder;
        try
        {
            StatusText = "Preparing the download…";
            var jobs = await copier.PlanDownloadAsync(items, folder, _lifetime.Token);
            var existing = ExistingFiles;
            HashSet<Guid> present = existing == ExistingFiles.Replace
                ? await Task.Run(() => jobs.Where(j => File.Exists(j.LocalPath)).Select(j => j.Id).ToHashSet())
                : [];
            // SPEC FR-64: replacing files on this PC is confirmed; declining skips the files that exist.
            var skip = present.Count > 0 && !_dialogs.ConfirmRisky("Replace files",
                present.Count == 1
                    ? $"1 file already exists in {folder} and will be replaced."
                    : $"{present.Count} files already exist in {folder} and will be replaced.", "Replace");
            Enqueue(jobs, j => skip && present.Contains(j.Id) ? ExistingFiles.Skip : existing);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = $"Download failed: {ex.Message}";
            _dialogs.ShowError("Download", ex.Message);
        }
    }

    private void Enqueue(IReadOnlyList<SftpCopyJob> jobs, Func<SftpCopyJob, ExistingFiles> existingFor)
    {
        if (jobs.Count == 0)
        {
            StatusText = "Nothing to copy (empty folders are skipped).";
            return;
        }

        foreach (var job in jobs)
        {
            var row = new SftpCopyViewModel(job, existingFor(job), _lifetime.Token);
            Copies.Add(row);
            _queue.Writer.TryWrite(row);
        }

        UpdateActive();
        StatusText = jobs.Count == 1 ? "1 file queued" : $"{jobs.Count} files queued";
        _loop ??= Task.Run(RunQueueAsync);
    }

    private void UpdateActive() => HasActiveCopies = Copies.Any(c => c.IsActive);

    [RelayCommand]
    private void ClearDone()
    {
        foreach (var row in Copies.Where(c => c.IsDone).ToList())
        {
            Copies.Remove(row);
            row.Cts.Dispose();
        }

        UpdateActive();
    }

    /// <summary>Copies the files one at a time, in order (SPEC FR-82).</summary>
    private async Task RunQueueAsync()
    {
        try
        {
            await foreach (var row in _queue.Reader.ReadAllAsync(_lifetime.Token))
            {
                if (_copier is not { } copier) continue;
                if (row.Cts.IsCancellationRequested)
                {
                    await Ui(() => { row.Apply(SftpCopyState.Cancelled, 0, null, null); UpdateActive(); });
                    continue;
                }

                var progress = new ThrottledProgress(this, row);
                try
                {
                    await copier.CopyAsync(row.Job, row.Existing, progress, row.Cts.Token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    row.Job.State = SftpCopyState.Failed;
                    row.Job.Error = ex.Message;
                }

                var (state, done, error, started) = (row.Job.State, row.Job.BytesDone, row.Job.Error, row.Job.StartedUtc);
                await Ui(() =>
                {
                    row.Apply(state, done, error, started);
                    UpdateActive();
                });
                if (state == SftpCopyState.Completed && row.Job.Direction == SftpDirection.Upload && RemotePath.Parent(row.Job.RemotePath) == _folder) ScheduleRefresh();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Shows the new files of an upload once the copies have settled for a moment.</summary>
    private void ScheduleRefresh()
    {
        var previous = Interlocked.Exchange(ref _refreshDebounce, new CancellationTokenSource());
        previous?.Cancel();
        var token = _refreshDebounce!.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(RefreshDelay, token);
                await Ui(() =>
                {
                    if (!_disposed && State == SftpViewState.Ready) _ = ListAsync(_folder);
                });
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    /// <summary>Reports a copy to the UI at most five times a second.</summary>
    private sealed class ThrottledProgress(SftpViewModel owner, SftpCopyViewModel row) : IProgress<SftpCopyJob>
    {
        private long _last = Stopwatch.GetTimestamp() - Stopwatch.Frequency;

        public void Report(SftpCopyJob value)
        {
            var now = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(_last, now) < ProgressInterval) return;
            _last = now;
            var (state, done, error, started) = (value.State, value.BytesDone, value.Error, value.StartedUtc);
            _ = owner.Ui(() => row.Apply(state, done, error, started));
        }
    }

    // ---- closing -----------------------------------------------------------------------------------------------

    /// <summary>
    /// <c>true</c> when the window may close: no copy is running, or the user chose to close anyway. SPEC FR-82
    /// </summary>
    public bool ConfirmClose() =>
        !HasActiveCopies || _dialogs.ConfirmRisky("Copies running",
            "Files are still being copied. Close anyway? Unfinished copies are cancelled and their partial files deleted.", "Close anyway");

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _refreshDebounce?.Cancel();
        _queue.Writer.TryComplete();
        await _lifetime.CancelAsync();
        if (_loop is { } loop)
        {
            // The copier deletes the partial file of the running copy before it returns.
            await Task.WhenAny(loop, Task.Delay(TimeSpan.FromSeconds(10)));
        }

        if (_fs is { } fs) await DisposeFileSystemAsync(fs);
        _fs = null;
    }

    private static async Task DisposeFileSystemAsync(IRemoteFileSystem fs)
    {
        try
        {
            if (fs is IAsyncDisposable a) await a.DisposeAsync();
            else if (fs is IDisposable d) d.Dispose();
        }
        catch (Exception)
        {
            // closing: nothing to do about a failing disconnect
        }
    }
}
