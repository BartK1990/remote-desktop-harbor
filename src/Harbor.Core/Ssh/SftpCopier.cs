using Harbor.Core.Transfer;

namespace Harbor.Core.Ssh;

public enum SftpDirection
{
    Upload,
    Download,
}

public enum SftpCopyState
{
    Queued,
    Copying,
    Retrying,
    Completed,
    Skipped,
    Failed,
    Cancelled,
}

/// <summary>One file of an SFTP copy, as listed in the explorer's copy list. SPEC FR-82</summary>
public sealed class SftpCopyJob
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public SftpDirection Direction { get; set; }

    /// <summary>The local file: the source of an upload, the destination of a download.</summary>
    public string LocalPath { get; set; } = "";

    /// <summary>The remote file (POSIX path): the destination of an upload, the source of a download.</summary>
    public string RemotePath { get; set; } = "";

    public string DisplayName { get; set; } = "";
    public long Length { get; set; }
    public long BytesDone { get; set; }
    public SftpCopyState State { get; set; } = SftpCopyState.Queued;
    public string? Error { get; set; }
    public DateTimeOffset? StartedUtc { get; set; }
}

/// <summary>
/// Plans and runs SFTP copies over an <see cref="IRemoteFileSystem"/>. Each file is written to
/// <c>&lt;name&gt;.harbor-part</c> and renamed when complete; after a dropped connection (<see cref="IOException"/>) the
/// copy reconnects and continues from the end of the partial file, until nothing was copied for
/// <see cref="GiveUpAfter"/>. Cancel deletes the partial file. SPEC FR-81, FR-82, ADR-0059
/// </summary>
public sealed class SftpCopier(IRemoteFileSystem remote, Func<TimeSpan, CancellationToken, Task>? delay = null, TimeProvider? time = null)
{
    private const int BufferSize = 256 * 1024;
    private static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(30);

    private readonly TimeProvider clock = time ?? TimeProvider.System;

    /// <summary>How long a copy may go without copying a byte before it fails. SPEC FR-82</summary>
    public static TimeSpan GiveUpAfter { get; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The files to upload: each file, and every file below each folder (recreated as
    /// <c>remoteFolder/&lt;folder name&gt;/…</c>). Empty folders are skipped; planning never changes the server.
    /// </summary>
    public Task<IReadOnlyList<SftpCopyJob>> PlanUploadAsync(IEnumerable<string> localPaths, string remoteFolder, CancellationToken ct)
    {
        var jobs = new List<SftpCopyJob>();
        foreach (var path in localPaths)
        {
            ct.ThrowIfCancellationRequested();
            var full = Path.GetFullPath(path);
            if (Directory.Exists(full)) AddFolder(jobs, full, RemotePath.Combine(remoteFolder, Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))),
                Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), ct);
            else if (File.Exists(full)) jobs.Add(UploadJob(full, RemotePath.Combine(remoteFolder, Path.GetFileName(full)), Path.GetFileName(full)));
            else throw new FileNotFoundException($"{path} was not found.", path);
        }

        return Task.FromResult<IReadOnlyList<SftpCopyJob>>(jobs);
    }

    private static void AddFolder(List<SftpCopyJob> jobs, string folder, string remoteFolder, string display, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        foreach (var file in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            jobs.Add(UploadJob(file, RemotePath.Combine(remoteFolder, name), display + "/" + name));
        }

        foreach (var sub in Directory.EnumerateDirectories(folder).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(sub);
            AddFolder(jobs, sub, RemotePath.Combine(remoteFolder, name), display + "/" + name, ct);
        }
    }

    private static SftpCopyJob UploadJob(string local, string remotePath, string display) => new()
    {
        Direction = SftpDirection.Upload,
        LocalPath = local,
        RemotePath = remotePath,
        DisplayName = display,
        Length = new FileInfo(local).Length,
    };

    /// <summary>
    /// The files to download: each file, and every file below each folder (listed with
    /// <see cref="IRemoteFileSystem.ListAsync"/>; links to folders inside a folder are not followed, to avoid loops).
    /// Local names come from <see cref="RemotePath.LocalNameFor"/>. Empty folders are skipped.
    /// </summary>
    public async Task<IReadOnlyList<SftpCopyJob>> PlanDownloadAsync(IEnumerable<RemoteItem> items, string localFolder, CancellationToken ct)
    {
        var jobs = new List<SftpCopyJob>();
        foreach (var item in items) await AddRemoteAsync(jobs, item, localFolder, "", ct).ConfigureAwait(false);
        return jobs;
    }

    private async Task AddRemoteAsync(List<SftpCopyJob> jobs, RemoteItem item, string localFolder, string displayPrefix, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var local = Path.Combine(localFolder, RemotePath.LocalNameFor(item.Name));
        var display = displayPrefix + item.Name;
        if (!item.IsDirectory)
        {
            jobs.Add(new SftpCopyJob
            {
                Direction = SftpDirection.Download,
                LocalPath = local,
                RemotePath = item.FullPath,
                DisplayName = display,
                Length = item.Length,
            });
            return;
        }

        var children = await remote.ListAsync(item.FullPath, ct).ConfigureAwait(false);
        foreach (var child in children.OrderBy(c => c.Name, StringComparer.Ordinal))
        {
            if (child.IsDirectory && child.IsSymbolicLink) continue;
            await AddRemoteAsync(jobs, child, local, display + "/", ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Copies one file. The outcome is in <see cref="SftpCopyJob.State"/> (and <see cref="SftpCopyJob.Error"/>);
    /// failures and cancellation do not throw.
    /// </summary>
    public async Task CopyAsync(SftpCopyJob job, ExistingFiles existing, IProgress<SftpCopyJob>? progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(job);
        job.StartedUtc ??= clock.GetUtcNow();
        job.Error = null;
        var lastProgress = clock.GetUtcNow();
        var wait = FirstWait;
        var buffer = new byte[BufferSize];

        void Set(SftpCopyState state)
        {
            job.State = state;
            progress?.Report(job);
        }

        while (true)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                Set(SftpCopyState.Copying);
                var outcome = await AttemptAsync(job, existing, progress, buffer, () => lastProgress = clock.GetUtcNow(), ct).ConfigureAwait(false);
                if (outcome is SftpCopyState.Completed or SftpCopyState.Skipped) job.Error = null; // an earlier retry's error is over
                Set(outcome);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await DeletePartialAsync(job).ConfigureAwait(false);
                Set(SftpCopyState.Cancelled);
                return;
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                job.Error = e.Message;
                Set(SftpCopyState.Failed);
                return;
            }
            catch (IOException e)
            {
                job.Error = e.Message;
                if (clock.GetUtcNow() - lastProgress >= GiveUpAfter)
                {
                    Set(SftpCopyState.Failed);
                    return;
                }

                Set(SftpCopyState.Retrying);
                try
                {
                    await (delay is null ? Task.Delay(wait, clock, ct) : delay(wait, ct)).ConfigureAwait(false);
                    wait = TimeSpan.FromTicks(Math.Min(wait.Ticks * 2, MaxWait.Ticks));
                    await remote.ReconnectAsync(ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    await DeletePartialAsync(job).ConfigureAwait(false);
                    Set(SftpCopyState.Cancelled);
                    return;
                }
                catch (IOException r)
                {
                    job.Error = r.Message; // still down: the next attempt fails the same way until we give up
                }
                catch (Exception r)
                {
                    job.Error = r.Message;
                    Set(SftpCopyState.Failed);
                    return;
                }
            }
            catch (Exception e)
            {
                job.Error = e.Message;
                Set(SftpCopyState.Failed);
                return;
            }
        }
    }

    private async Task<SftpCopyState> AttemptAsync(SftpCopyJob job, ExistingFiles existing, IProgress<SftpCopyJob>? progress,
        byte[] buffer, Action copiedSomething, CancellationToken ct)
    {
        var upload = job.Direction == SftpDirection.Upload;
        var destination = upload ? job.RemotePath : job.LocalPath;
        var partial = upload ? RemotePath.PartialPath(job.RemotePath) : job.LocalPath + RemotePath.PartialSuffix;

        var destinationExists = upload
            ? await remote.StatAsync(job.RemotePath, ct).ConfigureAwait(false) is not null
            : File.Exists(job.LocalPath);
        if (destinationExists)
        {
            switch (existing)
            {
                case ExistingFiles.Skip:
                    return SftpCopyState.Skipped;
                case ExistingFiles.Fail:
                    job.Error = $"{destination} already exists.";
                    return SftpCopyState.Failed;
            }
        }

        // The source: its current length decides whether a partial file can be continued.
        long length;
        if (upload)
        {
            var info = new FileInfo(job.LocalPath);
            if (!info.Exists) throw new FileNotFoundException($"{job.LocalPath} was not found.", job.LocalPath);
            length = info.Length;
        }
        else
        {
            var stat = await remote.StatAsync(job.RemotePath, ct).ConfigureAwait(false)
                ?? throw new FileNotFoundException($"{job.RemotePath} was not found.", job.RemotePath);
            length = stat.Length;
        }

        var restart = length != job.Length;
        job.Length = length;

        // Folders first, then how much of the partial file is already there.
        if (upload) await EnsureRemoteFolderAsync(RemotePath.Parent(job.RemotePath), ct).ConfigureAwait(false);
        else if (Path.GetDirectoryName(Path.GetFullPath(job.LocalPath)) is { Length: > 0 } dir) Directory.CreateDirectory(dir);

        var done = upload
            ? (await remote.StatAsync(partial, ct).ConfigureAwait(false))?.Length ?? 0
            : File.Exists(partial) ? new FileInfo(partial).Length : 0;
        if (done > 0 && (restart || done > length))
        {
            if (upload) await remote.DeleteFileAsync(partial, ct).ConfigureAwait(false);
            else File.Delete(partial);
            done = 0;
        }

        job.BytesDone = done;
        progress?.Report(job);

        if (upload)
        {
            await using var source = new FileStream(job.LocalPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
            source.Seek(done, SeekOrigin.Begin);
            await using var target = await remote.OpenAppendAsync(partial, ct).ConfigureAwait(false);
            await PumpAsync(job, source, target, buffer, progress, copiedSomething, ct).ConfigureAwait(false);
        }
        else
        {
            await using var source = await remote.OpenReadAsync(job.RemotePath, done, ct).ConfigureAwait(false);
            await using var target = new FileStream(partial, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1);
            target.Seek(done, SeekOrigin.Begin);
            await PumpAsync(job, source, target, buffer, progress, copiedSomething, ct).ConfigureAwait(false);
        }

        var replace = existing == ExistingFiles.Replace;
        if (upload) await remote.RenameAsync(partial, job.RemotePath, replace, ct).ConfigureAwait(false);
        else File.Move(partial, job.LocalPath, replace);

        job.BytesDone = job.Length;
        return SftpCopyState.Completed;
    }

    private static async Task PumpAsync(SftpCopyJob job, Stream source, Stream target, byte[] buffer, IProgress<SftpCopyJob>? progress,
        Action copiedSomething, CancellationToken ct)
    {
        int read;
        while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            job.BytesDone += read;
            copiedSomething();
            progress?.Report(job);
        }

        await target.FlushAsync(ct).ConfigureAwait(false);
    }

    // Creates the missing folders of a path, from the first one that is missing downwards.
    private async Task EnsureRemoteFolderAsync(string folder, CancellationToken ct)
    {
        var missing = new Stack<string>();
        var current = RemotePath.Normalize(folder);
        while (!RemotePath.IsRoot(current) && current != "." && current.Length > 0 &&
            await remote.StatAsync(current, ct).ConfigureAwait(false) is null)
        {
            missing.Push(current);
            current = RemotePath.Parent(current);
        }

        while (missing.Count > 0) await remote.CreateDirectoryAsync(missing.Pop(), ct).ConfigureAwait(false);
    }

    private async Task DeletePartialAsync(SftpCopyJob job)
    {
        try
        {
            if (job.Direction == SftpDirection.Upload) await remote.DeleteFileAsync(RemotePath.PartialPath(job.RemotePath), CancellationToken.None).ConfigureAwait(false);
            else File.Delete(job.LocalPath + RemotePath.PartialSuffix);
        }
        catch (Exception)
        {
            // best effort: a dropped connection may leave the partial file, which the next copy resumes or replaces
        }
    }
}
