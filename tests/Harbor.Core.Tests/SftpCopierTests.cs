using Harbor.Core.Ssh;
using Harbor.Core.Transfer;

namespace Harbor.Core.Tests;

// SPEC FR-81, FR-82: SFTP copier with resume, retry and cancel.
public class SftpCopierTests : IDisposable
{
    private readonly string local = Path.Combine(Path.GetTempPath(), "harbor-sftp-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRemote remote = new();

    public SftpCopierTests() => Directory.CreateDirectory(local);

    public void Dispose()
    {
        if (Directory.Exists(local)) Directory.Delete(local, recursive: true);
    }

    private string LocalFile(string name, int size)
    {
        var path = Path.Combine(local, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Data(size));
        return path;
    }

    private static byte[] Data(int size)
    {
        var data = new byte[size];
        for (var i = 0; i < size; i++) data[i] = (byte)(i * 31 + 7);
        return data;
    }

    private SftpCopier Copier(ManualTime? time = null) =>
        new(remote, time is null ? (_, _) => Task.CompletedTask : (t, _) => { time.Advance(t); return Task.CompletedTask; }, time);

    [Fact]
    public async Task Upload_writes_via_the_partial_file_and_renames()
    {
        var path = LocalFile("a.bin", 600_000);
        var copier = Copier();
        var jobs = await copier.PlanUploadAsync([path], "/home/me/new/dir", default);
        var job = Assert.Single(jobs);
        Assert.Equal("/home/me/new/dir/a.bin", job.RemotePath);
        Assert.Equal(600_000, job.Length);
        Assert.Empty(remote.Files); // planning does not touch the server

        var reports = new List<(SftpCopyState, long)>();
        await copier.CopyAsync(job, ExistingFiles.Fail, new Progress0(j => reports.Add((j.State, j.BytesDone))), default);

        Assert.Equal(SftpCopyState.Completed, job.State);
        Assert.Equal(600_000, job.BytesDone);
        Assert.Equal(Data(600_000), remote.Files["/home/me/new/dir/a.bin"]);
        Assert.DoesNotContain(remote.Files.Keys, k => k.EndsWith(".harbor-part", StringComparison.Ordinal));
        Assert.Contains("/home/me/new/dir", remote.Directories);
        Assert.Contains("/home/me/new", remote.Directories);
        Assert.Contains(reports, r => r.Item2 == 262_144);
        Assert.NotNull(job.StartedUtc);
    }

    [Fact]
    public async Task Dropped_connection_resumes_from_the_end_of_the_partial_file()
    {
        var path = LocalFile("a.bin", 700_000);
        remote.FailWriteAfter = 300_000;
        var copier = Copier();
        var job = (await copier.PlanUploadAsync([path], "/d", default)).Single();
        var states = new List<SftpCopyState>();
        await copier.CopyAsync(job, ExistingFiles.Fail, new Progress0(j => states.Add(j.State)), default);

        Assert.Equal(SftpCopyState.Completed, job.State);
        Assert.Contains(SftpCopyState.Retrying, states);
        Assert.Equal(1, remote.Reconnects);
        Assert.Null(job.Error); // the retry's error is not shown on a completed copy
        Assert.Equal(Data(700_000), remote.Files["/d/a.bin"]);
        Assert.Equal([0L, 524_288L], remote.AppendStartLengths.ToArray()); // second try continued after the two buffers written before the drop
    }

    [Fact]
    public async Task Larger_partial_than_the_source_is_started_over()
    {
        var path = LocalFile("a.bin", 1000);
        remote.Files["/d/a.bin.harbor-part"] = new byte[5000];
        remote.Directories.Add("/d");
        var job = (await Copier().PlanUploadAsync([path], "/d", default)).Single();
        await Copier().CopyAsync(job, ExistingFiles.Fail, null, default);
        Assert.Equal(Data(1000), remote.Files["/d/a.bin"]);
    }

    [Fact]
    public async Task Existing_remote_file_fail_skip_replace()
    {
        var path = LocalFile("a.bin", 100);
        remote.Directories.Add("/d");
        remote.Files["/d/a.bin"] = [1, 2, 3];
        var copier = Copier();

        var failed = (await copier.PlanUploadAsync([path], "/d", default)).Single();
        await copier.CopyAsync(failed, ExistingFiles.Fail, null, default);
        Assert.Equal(SftpCopyState.Failed, failed.State);
        Assert.Equal("/d/a.bin already exists.", failed.Error);

        var skipped = (await copier.PlanUploadAsync([path], "/d", default)).Single();
        await copier.CopyAsync(skipped, ExistingFiles.Skip, null, default);
        Assert.Equal(SftpCopyState.Skipped, skipped.State);
        Assert.Equal([1, 2, 3], remote.Files["/d/a.bin"]);
        Assert.DoesNotContain("/d/a.bin.harbor-part", remote.Files.Keys);

        var replaced = (await copier.PlanUploadAsync([path], "/d", default)).Single();
        await copier.CopyAsync(replaced, ExistingFiles.Replace, null, default);
        Assert.Equal(SftpCopyState.Completed, replaced.State);
        Assert.Equal(Data(100), remote.Files["/d/a.bin"]);
    }

    [Fact]
    public async Task Cancel_deletes_the_partial_file_and_does_not_throw()
    {
        var path = LocalFile("a.bin", 800_000);
        using var cts = new CancellationTokenSource();
        var job = (await Copier().PlanUploadAsync([path], "/d", default)).Single();
        var progress = new Progress0(j =>
        {
            if (j.BytesDone >= 262_144) cts.Cancel();
        });
        await Copier().CopyAsync(job, ExistingFiles.Fail, progress, cts.Token);

        Assert.Equal(SftpCopyState.Cancelled, job.State);
        Assert.DoesNotContain(remote.Files.Keys, k => k.StartsWith("/d/a.bin", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Download_copies_via_partial_and_names_files_for_windows()
    {
        remote.Files["/srv/re:port?.txt"] = Data(500_000);
        var item = new RemoteItem("re:port?.txt", "/srv/re:port?.txt", false, false, 500_000, DateTime.UtcNow, "-rw-r--r--");
        var copier = Copier();
        var job = (await copier.PlanDownloadAsync([item], local, default)).Single();
        Assert.Equal(Path.Combine(local, "re_port_.txt"), job.LocalPath);

        await copier.CopyAsync(job, ExistingFiles.Fail, null, default);

        Assert.Equal(SftpCopyState.Completed, job.State);
        Assert.Equal(Data(500_000), File.ReadAllBytes(job.LocalPath));
        Assert.False(File.Exists(job.LocalPath + ".harbor-part"));
    }

    [Fact]
    public async Task Download_resumes_after_a_dropped_connection()
    {
        remote.Files["/f.bin"] = Data(700_000);
        remote.FailReadAfter = 300_000;
        var item = new RemoteItem("f.bin", "/f.bin", false, false, 700_000, DateTime.UtcNow, "");
        var copier = Copier();
        var job = (await copier.PlanDownloadAsync([item], local, default)).Single();
        await copier.CopyAsync(job, ExistingFiles.Fail, null, default);

        Assert.Equal(SftpCopyState.Completed, job.State);
        Assert.Equal(Data(700_000), File.ReadAllBytes(job.LocalPath));
        Assert.Equal([0L, 524_288L], remote.ReadOffsets.ToArray());
    }

    [Fact]
    public async Task Download_existing_file_fail_skip_replace_and_cancel()
    {
        remote.Files["/f.bin"] = Data(1000);
        var item = new RemoteItem("f.bin", "/f.bin", false, false, 1000, DateTime.UtcNow, "");
        var target = Path.Combine(local, "f.bin");
        File.WriteAllBytes(target, [9]);
        var copier = Copier();

        var a = (await copier.PlanDownloadAsync([item], local, default)).Single();
        await copier.CopyAsync(a, ExistingFiles.Fail, null, default);
        Assert.Equal(SftpCopyState.Failed, a.State);
        await copier.CopyAsync(a, ExistingFiles.Skip, null, default);
        Assert.Equal(SftpCopyState.Skipped, a.State);
        Assert.Equal([9], File.ReadAllBytes(target));
        Assert.False(File.Exists(target + ".harbor-part"));
        await copier.CopyAsync(a, ExistingFiles.Replace, null, default);
        Assert.Equal(SftpCopyState.Completed, a.State);
        Assert.Equal(Data(1000), File.ReadAllBytes(target));

        File.Delete(target);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var b = (await copier.PlanDownloadAsync([item], local, default)).Single();
        await copier.CopyAsync(b, ExistingFiles.Fail, null, cts.Token);
        Assert.Equal(SftpCopyState.Cancelled, b.State);
        Assert.False(File.Exists(target + ".harbor-part"));
    }

    [Fact]
    public async Task Missing_local_source_fails_without_retry()
    {
        var job = new SftpCopyJob { Direction = SftpDirection.Upload, LocalPath = Path.Combine(local, "nope"), RemotePath = "/d/nope" };
        await Copier().CopyAsync(job, ExistingFiles.Fail, null, default);
        Assert.Equal(SftpCopyState.Failed, job.State);
        Assert.Equal(0, remote.Reconnects);
    }

    [Fact]
    public async Task Other_errors_fail_without_retry()
    {
        var path = LocalFile("a.bin", 10);
        remote.ThrowOnOpenAppend = new UnauthorizedAccessException("denied");
        var job = (await Copier().PlanUploadAsync([path], "/d", default)).Single();
        await Copier().CopyAsync(job, ExistingFiles.Fail, null, default);
        Assert.Equal(SftpCopyState.Failed, job.State);
        Assert.Equal("denied", job.Error);
        Assert.Equal(0, remote.Reconnects);
    }

    [Fact]
    public async Task Gives_up_when_nothing_is_copied_for_ten_minutes()
    {
        var path = LocalFile("a.bin", 10);
        remote.ThrowOnOpenAppend = new IOException("connection lost");
        var time = new ManualTime();
        var copier = Copier(time);
        var job = (await copier.PlanUploadAsync([path], "/d", default)).Single();
        await copier.CopyAsync(job, ExistingFiles.Fail, null, default);

        Assert.Equal(SftpCopyState.Failed, job.State);
        Assert.Equal("connection lost", job.Error);
        Assert.True(time.GetUtcNow() - time.Start >= SftpCopier.GiveUpAfter);
        Assert.True(remote.Reconnects > 5);
    }

    [Fact]
    public async Task Retry_waits_double_up_to_thirty_seconds()
    {
        var path = LocalFile("a.bin", 10);
        remote.ThrowOnOpenAppend = new IOException("down");
        var waits = new List<TimeSpan>();
        var time = new ManualTime();
        var copier = new SftpCopier(remote, (t, _) => { waits.Add(t); time.Advance(t); return Task.CompletedTask; }, time);
        var job = (await copier.PlanUploadAsync([path], "/d", default)).Single();
        await copier.CopyAsync(job, ExistingFiles.Fail, null, default);
        Assert.Equal([1, 2, 4, 8, 16, 30, 30], waits.Take(7).Select(w => (int)w.TotalSeconds));
    }

    [Fact]
    public async Task Upload_plan_of_a_folder_tree_recreates_the_structure_and_skips_empty_folders()
    {
        LocalFile("tree/a.txt", 1);
        LocalFile("tree/sub/b.txt", 2);
        LocalFile("tree/sub/deeper/c.txt", 3);
        Directory.CreateDirectory(Path.Combine(local, "tree", "empty"));
        var single = LocalFile("single.txt", 4);

        var jobs = await Copier().PlanUploadAsync([Path.Combine(local, "tree"), single], "/up", default);

        Assert.Equal(
            ["/up/tree/a.txt", "/up/tree/sub/b.txt", "/up/tree/sub/deeper/c.txt", "/up/single.txt"],
            jobs.Select(j => j.RemotePath));
        Assert.Equal(["tree/a.txt", "tree/sub/b.txt", "tree/sub/deeper/c.txt", "single.txt"], jobs.Select(j => j.DisplayName));
        Assert.Equal([1L, 2, 3, 4], jobs.Select(j => j.Length));
        Assert.Empty(remote.Directories);

        foreach (var job in jobs) await Copier().CopyAsync(job, ExistingFiles.Fail, null, default);
        Assert.All(jobs, j => Assert.Equal(SftpCopyState.Completed, j.State));
        Assert.Contains("/up/tree/sub/deeper", remote.Directories);
    }

    [Fact]
    public async Task Download_plan_lists_folders_recursively()
    {
        remote.Directories.Add("/srv/dir");
        remote.Files["/srv/dir/a.txt"] = Data(3);
        remote.Files["/srv/dir/sub/b.txt"] = Data(5);
        remote.Directories.Add("/srv/dir/sub");
        var dir = new RemoteItem("dir", "/srv/dir", true, false, 0, DateTime.UtcNow, "drwxr-xr-x");

        var jobs = await Copier().PlanDownloadAsync([dir], local, default);

        Assert.Equal([Path.Combine(local, "dir", "a.txt"), Path.Combine(local, "dir", "sub", "b.txt")], jobs.Select(j => j.LocalPath));
        Assert.Equal(["/srv/dir/a.txt", "/srv/dir/sub/b.txt"], jobs.Select(j => j.RemotePath));
        Assert.Equal([3L, 5], jobs.Select(j => j.Length));
    }

    private sealed class Progress0(Action<SftpCopyJob> report) : IProgress<SftpCopyJob>
    {
        public void Report(SftpCopyJob value) => report(value);
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public DateTimeOffset Start { get; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan by) => now += by;
    }

    /// <summary>An in-memory server. Streams throw <see cref="IOException"/> once after the configured number of bytes.</summary>
    private sealed class FakeRemote : IRemoteFileSystem
    {
        public Dictionary<string, byte[]> Files { get; } = [];
        public HashSet<string> Directories { get; } = [];
        public int Reconnects { get; private set; }
        public long? FailWriteAfter { get; set; }
        public long? FailReadAfter { get; set; }
        public Exception? ThrowOnOpenAppend { get; set; }
        public List<long> AppendStartLengths { get; } = [];
        public List<long> ReadOffsets { get; } = [];

        public Task<RemoteItem?> StatAsync(string path, CancellationToken ct)
        {
            path = RemotePath.Normalize(path);
            if (Files.TryGetValue(path, out var data)) return Task.FromResult<RemoteItem?>(new(RemotePath.Name(path), path, false, false, data.Length, DateTime.UtcNow, ""));
            if (Directories.Contains(path)) return Task.FromResult<RemoteItem?>(new(RemotePath.Name(path), path, true, false, 0, DateTime.UtcNow, ""));
            return Task.FromResult<RemoteItem?>(null);
        }

        public Task<IReadOnlyList<RemoteItem>> ListAsync(string path, CancellationToken ct)
        {
            path = RemotePath.Normalize(path);
            var items = new List<RemoteItem>();
            foreach (var (file, data) in Files.Where(f => RemotePath.Parent(f.Key) == path))
            {
                items.Add(new RemoteItem(RemotePath.Name(file), file, false, false, data.Length, DateTime.UtcNow, ""));
            }

            foreach (var dir in Directories.Where(d => RemotePath.Parent(d) == path && d != path))
            {
                items.Add(new RemoteItem(RemotePath.Name(dir), dir, true, false, 0, DateTime.UtcNow, ""));
            }

            return Task.FromResult<IReadOnlyList<RemoteItem>>(items);
        }

        public Task<Stream> OpenReadAsync(string path, long offset, CancellationToken ct)
        {
            ReadOffsets.Add(offset);
            var data = Files[path];
            var stream = new FailingStream(new MemoryStream(data) { Position = offset }, FailReadAfter, () => FailReadAfter = null);
            return Task.FromResult<Stream>(stream);
        }

        public Task<Stream> OpenAppendAsync(string path, CancellationToken ct)
        {
            if (ThrowOnOpenAppend is { } e) throw e;
            if (!Files.TryGetValue(path, out var existing)) Files[path] = existing = [];
            AppendStartLengths.Add(existing.Length);
            var target = new MemoryStream();
            target.Write(existing);
            var stream = new FailingStream(target, FailWriteAfter, () => FailWriteAfter = null, onChange: () => Files[path] = target.ToArray());
            return Task.FromResult<Stream>(stream);
        }

        public Task CreateDirectoryAsync(string path, CancellationToken ct)
        {
            Directories.Add(RemotePath.Normalize(path));
            return Task.CompletedTask;
        }

        public Task RenameAsync(string from, string to, bool overwrite, CancellationToken ct)
        {
            if (Files.ContainsKey(to) && !overwrite) throw new IOException("exists");
            Files[to] = Files[from];
            Files.Remove(from);
            return Task.CompletedTask;
        }

        public Task DeleteFileAsync(string path, CancellationToken ct)
        {
            Files.Remove(path);
            return Task.CompletedTask;
        }

        public Task DeleteDirectoryAsync(string path, CancellationToken ct)
        {
            Directories.Remove(path);
            return Task.CompletedTask;
        }

        public Task ReconnectAsync(CancellationToken ct)
        {
            Reconnects++;
            return Task.CompletedTask;
        }
    }

    // Passes bytes through; after the limit it keeps what was transferred in whole buffers and throws once.
    private sealed class FailingStream(MemoryStream inner, long? limit, Action disarm, Action? onChange = null) : Stream
    {
        private long moved;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => throw new NotSupportedException(); }
        public override void Flush() => onChange?.Invoke();
        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            onChange?.Invoke();
            return Task.CompletedTask;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Check();
            var n = await inner.ReadAsync(buffer, cancellationToken);
            moved += n;
            return n;
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Check();
            await inner.WriteAsync(buffer, cancellationToken);
            moved += buffer.Length;
            onChange?.Invoke(); // what was written stays on the "server" even if the connection drops
        }

        private void Check()
        {
            if (limit is { } l && moved >= l)
            {
                disarm();
                throw new IOException("connection dropped");
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
