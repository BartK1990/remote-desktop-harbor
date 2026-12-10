using System.Net.Sockets;
using System.Text;
using Harbor.Core.Ssh;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Sftp;

namespace Harbor.Ssh;

/// <summary>
/// An SFTP connection (SSH.NET) used by the file explorer and by <see cref="SftpCopier"/>. Connection problems surface
/// as <see cref="IOException"/> (the copier reconnects and retries), a refused sign-in as <see cref="SshSignInException"/>.
/// SPEC FR-81, FR-82, ADR-0059
/// </summary>
public sealed class SftpSession : IRemoteFileSystem, IDisposable
{
    private readonly SshTarget target;
    private readonly Func<ServerHostKey, bool> trustHostKey;
    private SftpClient client;
    private RawSftp? raw;
    private bool disposed;

    private SftpSession(SshTarget target, Func<ServerHostKey, bool> trustHostKey)
    {
        this.target = target;
        this.trustHostKey = trustHostKey;
        client = null!;
        HomeDirectory = "/";
    }

    /// <summary>The working directory after connecting (normally the user's home folder).</summary>
    public string HomeDirectory { get; private set; }

    private IReadOnlyList<string> preferredKeyTypes = [];

    /// <summary>Whether the connection is open.</summary>
    public bool IsConnected => !disposed && client.IsConnected;

    /// <summary>
    /// Connects and signs in. <paramref name="trustHostKey"/> decides about the server's key (called on the connecting
    /// thread); an untrusted key aborts the connection with <see cref="SshSignInException"/>.
    /// <paramref name="preferredKeyTypes"/> (the key types known for the host, <c>KnownHosts.KeyTypesFor</c>) are negotiated
    /// first, so the server shows the key the host key check compared. SPEC FR-80
    /// </summary>
    public static async Task<SftpSession> ConnectAsync(SshTarget target, Func<ServerHostKey, bool> trustHostKey, CancellationToken ct,
        IReadOnlyList<string>? preferredKeyTypes = null)
    {
        var session = new SftpSession(target, trustHostKey) { preferredKeyTypes = preferredKeyTypes ?? [] };
        try
        {
            await session.OpenAsync(ct).ConfigureAwait(false);
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    private async Task OpenAsync(CancellationToken ct)
    {
        var info = SshConnectionFactory.Create(target);
        SshHostKeyReader.PreferHostKeyTypes(info.HostKeyAlgorithms, preferredKeyTypes);
        var created = new SftpClient(info) { KeepAliveInterval = TimeSpan.FromSeconds(30), OperationTimeout = TimeSpan.FromSeconds(60) };
        ServerHostKey? rejected = null;
        created.HostKeyReceived += (_, e) =>
        {
            var key = new ServerHostKey(e.HostKeyName, e.HostKey);
            e.CanTrust = trustHostKey(key);
            if (!e.CanTrust) rejected = key;
        };
        var old = client;
        client = created;
        raw = null;
        old?.Dispose();
        try
        {
            await created.ConnectAsync(ct).ConfigureAwait(false);
            HomeDirectory = created.WorkingDirectory;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (rejected is not null)
            {
                throw new SshSignInException($"The host key of {SshCommandLine.HostForSsh(target.Host)} is not trusted.", ex);
            }

            throw Map(ex, null) ?? ex;
        }
    }

    /// <inheritdoc />
    public Task ReconnectAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        try { if (client.IsConnected) client.Disconnect(); } catch (Exception) { /* dropped already */ }
        return OpenAsync(ct);
    }

    /// <inheritdoc />
    public Task<RemoteItem?> StatAsync(string path, CancellationToken ct) => Run(async () =>
    {
        try
        {
            var file = await client.GetAsync(path, ct).ConfigureAwait(false);
            return (RemoteItem?)await ToItemAsync(file, ct).ConfigureAwait(false);
        }
        catch (SftpPathNotFoundException)
        {
            return null;
        }
    }, path);

    /// <inheritdoc />
    public Task<IReadOnlyList<RemoteItem>> ListAsync(string path, CancellationToken ct) => Run(async () =>
    {
        var items = new List<RemoteItem>();
        await foreach (var file in client.ListDirectoryAsync(path, ct).ConfigureAwait(false))
        {
            if (file.Name is "." or "..") continue;
            items.Add(await ToItemAsync(file, ct).ConfigureAwait(false));
        }

        return (IReadOnlyList<RemoteItem>)items;
    }, path);

    /// <inheritdoc />
    public Task<Stream> OpenReadAsync(string path, long offset, CancellationToken ct) => Run(async () =>
    {
        var stream = await client.OpenAsync(path, FileMode.Open, FileAccess.Read, ct).ConfigureAwait(false);
        try
        {
            if (offset > 0) stream.Seek(offset, SeekOrigin.Begin);
            return (Stream)new MappedStream(stream, this, path);
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }, path);

    /// <inheritdoc />
    public Task<Stream> OpenAppendAsync(string path, CancellationToken ct) => Run(async () =>
    {
        // FileMode.Append creates a missing file and positions the stream at its end.
        var stream = await client.OpenAsync(path, FileMode.Append, FileAccess.Write, ct).ConfigureAwait(false);
        return (Stream)new MappedStream(stream, this, path);
    }, path);

    /// <inheritdoc />
    public Task CreateDirectoryAsync(string path, CancellationToken ct) => Run(async () =>
    {
        if (await ExistsAsDirectoryAsync(path, ct).ConfigureAwait(false)) return 0;
        try
        {
            await client.CreateDirectoryAsync(path, ct).ConfigureAwait(false);
        }
        catch (SshException)
        {
            // Created by someone else in the meantime? Otherwise the failure stands.
            if (!await ExistsAsDirectoryAsync(path, ct).ConfigureAwait(false)) throw;
        }

        return 0;
    }, path);

    /// <inheritdoc />
    /// <remarks>Renames <paramref name="from"/> itself, also when it is a symbolic link (<see cref="RawSftp"/>). SPEC FR-81</remarks>
    public Task RenameAsync(string from, string to, bool overwrite, CancellationToken ct) => Run(async () =>
    {
        var requests = Raw;
        var exists = await ExistsItselfAsync(requests, to, ct).ConfigureAwait(false);
        if (exists && !overwrite) throw new InvalidOperationException($"{to} already exists.");
        if (!exists)
        {
            await requests.RenameAsync(from, to, ct).ConfigureAwait(false);
            return 0;
        }

        try
        {
            // posix-rename@openssh.com replaces atomically.
            await requests.PosixRenameAsync(from, to, ct).ConfigureAwait(false);
        }
        catch (SshException ex) when (ex is not SshConnectionException and not SshOperationTimeoutException and not SshAuthenticationException)
        {
            await requests.RemoveAsync(to, ct).ConfigureAwait(false);
            await requests.RenameAsync(from, to, ct).ConfigureAwait(false);
        }

        return 0;
    }, from);

    /// <inheritdoc />
    /// <remarks>A symbolic link is deleted itself, never the file it points to (<see cref="RawSftp"/>). SPEC FR-81</remarks>
    public Task DeleteFileAsync(string path, CancellationToken ct) => Run(async () =>
    {
        try
        {
            await Raw.RemoveAsync(path, ct).ConfigureAwait(false);
        }
        catch (SftpPathNotFoundException)
        {
            // Already gone.
        }

        return 0;
    }, path);

    /// <inheritdoc />
    public Task DeleteDirectoryAsync(string path, CancellationToken ct) => Run(async () =>
    {
        await Raw.RemoveDirectoryAsync(path, ct).ConfigureAwait(false);
        return 0;
    }, path);

    /// <summary>
    /// Deletes a file, or a folder with everything in it. Symbolic links are removed, never followed. SPEC FR-81
    /// </summary>
    public async Task DeleteTreeAsync(RemoteItem item, CancellationToken ct)
    {
        if (!item.IsDirectory || item.IsSymbolicLink)
        {
            await DeleteFileAsync(item.FullPath, ct).ConfigureAwait(false);
            return;
        }

        foreach (var child in await ListAsync(item.FullPath, ct).ConfigureAwait(false))
        {
            await DeleteTreeAsync(child, ct).ConfigureAwait(false);
        }

        await DeleteDirectoryAsync(item.FullPath, ct).ConfigureAwait(false);
    }

    /// <summary>The absolute form of <paramref name="path"/> (resolves <c>.</c>, <c>..</c> and links) as the server sees it.</summary>
    public Task<string> RealPathAsync(string path, CancellationToken ct) => Run(async () =>
    {
        var file = await client.GetAsync(path, ct).ConfigureAwait(false);
        return file.FullName;
    }, path);

    /// <inheritdoc />
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        client?.Dispose();
    }

    private async Task<bool> ExistsAsDirectoryAsync(string path, CancellationToken ct)
    {
        try
        {
            var attrs = await client.GetAttributesAsync(path, ct).ConfigureAwait(false);
            return attrs.IsDirectory;
        }
        catch (SftpPathNotFoundException)
        {
            return false;
        }
    }

    private async Task<RemoteItem> ToItemAsync(ISftpFile file, CancellationToken ct)
    {
        var isDirectory = file.IsDirectory;
        var isLink = file.IsSymbolicLink;
        var length = file.Length;
        if (isLink)
        {
            try
            {
                var target = await client.GetAttributesAsync(file.FullName, ct).ConfigureAwait(false);
                isDirectory = target.IsDirectory;
                if (!isDirectory) length = target.Size;
            }
            catch (Exception ex) when (ex is SshException or IOException)
            {
                isDirectory = false; // dangling or unreadable link: treat as a file
            }
        }

        return new RemoteItem(file.Name, file.FullName, isDirectory, isLink, isDirectory ? 0 : length, file.LastWriteTimeUtc, Permissions(file));
    }

    internal static string Permissions(ISftpFile f)
    {
        var sb = new StringBuilder(10);
        sb.Append(f.IsSymbolicLink ? 'l' : f.IsDirectory ? 'd' : f.IsRegularFile ? '-' : f.IsSocket ? 's' : f.IsNamedPipe ? 'p' : f.IsBlockDevice ? 'b' : f.IsCharacterDevice ? 'c' : '-');
        sb.Append(f.OwnerCanRead ? 'r' : '-').Append(f.OwnerCanWrite ? 'w' : '-').Append(f.OwnerCanExecute ? 'x' : '-');
        sb.Append(f.GroupCanRead ? 'r' : '-').Append(f.GroupCanWrite ? 'w' : '-').Append(f.GroupCanExecute ? 'x' : '-');
        sb.Append(f.OthersCanRead ? 'r' : '-').Append(f.OthersCanWrite ? 'w' : '-').Append(f.OthersCanExecute ? 'x' : '-');
        return sb.ToString();
    }

    private RawSftp Raw => raw ??= RawSftp.Bind(client);

    private static async Task<bool> ExistsItselfAsync(RawSftp requests, string path, CancellationToken ct)
    {
        try
        {
            await requests.LStatAsync(path, ct).ConfigureAwait(false);
            return true;
        }
        catch (SftpPathNotFoundException)
        {
            return false;
        }
    }

    // The single place that maps SSH.NET failures to the exceptions of IRemoteFileSystem.
    private async Task<T> Run<T>(Func<Task<T>> operation, string? path)
    {
        ThrowIfDisposed();
        if (!client.IsConnected) throw new IOException($"The connection to {SshCommandLine.HostForSsh(target.Host)} is closed.");
        try
        {
            return await operation().ConfigureAwait(false);
        }
        catch (Exception ex) when (Map(ex, path) is { } mapped)
        {
            throw mapped;
        }
    }

    private async Task Run(Func<Task<int>> operation, string? path) => await Run<int>(operation, path).ConfigureAwait(false);

    internal Exception? Map(Exception ex, string? path) => ex switch
    {
        SftpPathNotFoundException => new FileNotFoundException($"{path ?? "The path"} does not exist.", path, ex),
        NotSupportedException => new InvalidOperationException(ex.Message, ex),
        SftpPermissionDeniedException => new UnauthorizedAccessException($"Permission denied: {path}.", ex),
        SshAuthenticationException => new SshSignInException($"{SshCommandLine.HostForSsh(target.Host)} refused the sign-in: {ex.Message}", ex),
        SshConnectionException or SocketException or SshOperationTimeoutException or ProxyException or ObjectDisposedException =>
            new IOException($"The connection to {SshCommandLine.HostForSsh(target.Host)} failed: {ex.Message}", ex),
        _ => null,
    };

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);
}
