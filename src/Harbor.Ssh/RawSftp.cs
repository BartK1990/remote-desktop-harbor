using System.Reflection;
using Harbor.Core.Ssh;
using Renci.SshNet;
using Renci.SshNet.Sftp;

namespace Harbor.Ssh;

/// <summary>
/// SFTP requests on a path exactly as given. <see cref="SftpClient"/> first resolves every path with <c>realpath</c>,
/// which follows a symbolic link in the last part of the path: <c>DeleteFile("link")</c> deletes the file the link
/// points to and <c>RenameFile("link", …)</c> renames it. Deleting, renaming and stat-ing an item of the file explorer
/// must act on the link itself (SPEC FR-81), so these go to SSH.NET's SFTP session directly. The session is internal to
/// SSH.NET; <see cref="Bind"/> fails loudly (and <c>RawSftpTests</c> fails the build) when a new version changes it, so
/// the explorer never falls back to following links.
/// </summary>
internal sealed class RawSftp
{
    private static readonly FieldInfo? SessionField =
        typeof(SftpClient).GetField("_sftpSession", BindingFlags.NonPublic | BindingFlags.Instance);

    private static readonly Type? SessionType = SessionField?.FieldType;
    private static readonly MethodInfo? Remove = Method("RequestRemoveAsync", typeof(string), typeof(CancellationToken));
    private static readonly MethodInfo? RmDir = Method("RequestRmDirAsync", typeof(string), typeof(CancellationToken));
    private static readonly MethodInfo? Rename = Method("RequestRenameAsync", typeof(string), typeof(string), typeof(CancellationToken));
    private static readonly MethodInfo? PosixRename = Method("RequestPosixRename", typeof(string), typeof(string));
    private static readonly MethodInfo? LStat = Method("RequestLStatAsync", typeof(string), typeof(CancellationToken));

    private readonly SftpClient client;
    private readonly object session;

    private RawSftp(SftpClient client, object session)
    {
        this.client = client;
        this.session = session;
    }

    /// <summary>Whether this SSH.NET version has every request this class needs.</summary>
    internal static bool IsSupported =>
        SessionField is not null && Remove is not null && RmDir is not null && Rename is not null && PosixRename is not null && LStat is not null;

    /// <summary>The raw requests of a connected <paramref name="client"/>.</summary>
    /// <exception cref="NotSupportedException">This SSH.NET version does not expose the requests.</exception>
    internal static RawSftp Bind(SftpClient client)
    {
        if (!IsSupported || SessionField!.GetValue(client) is not { } session)
        {
            throw new NotSupportedException(
                "This version of the SSH library cannot delete or rename symbolic links safely, so the file explorer does not change the server.");
        }

        return new RawSftp(client, session);
    }

    /// <summary>Deletes the file or symbolic link at <paramref name="path"/> (never the target of a link).</summary>
    public Task RemoveAsync(string path, CancellationToken ct) => Invoke(Remove!, Absolute(path), ct);

    /// <summary>Deletes the empty folder at <paramref name="path"/>.</summary>
    public Task RemoveDirectoryAsync(string path, CancellationToken ct) => Invoke(RmDir!, Absolute(path), ct);

    /// <summary>Renames the item at <paramref name="from"/> itself (a link stays a link pointing where it did).</summary>
    public Task RenameAsync(string from, string to, CancellationToken ct) => Invoke(Rename!, Absolute(from), Absolute(to), ct);

    /// <summary><c>posix-rename@openssh.com</c>: replaces <paramref name="to"/> (the item itself, not a link's target) atomically.</summary>
    public Task PosixRenameAsync(string from, string to, CancellationToken ct)
    {
        var (a, b) = (Absolute(from), Absolute(to));
        return Task.Run(() => Unwrap(() => PosixRename!.Invoke(session, [a, b])), ct);
    }

    /// <summary>The attributes of <paramref name="path"/> itself (a link is reported as a link).</summary>
    public async Task<SftpFileAttributes> LStatAsync(string path, CancellationToken ct)
    {
        var task = (Task<SftpFileAttributes>)Unwrap(() => LStat!.Invoke(session, [Absolute(path), ct]))!;
        return await task.ConfigureAwait(false);
    }

    private string Absolute(string path) =>
        path.StartsWith('/') ? path : RemotePath.Combine(client.WorkingDirectory, path);

    private Task Invoke(MethodInfo method, params object[] args) => (Task)Unwrap(() => method.Invoke(session, args))!;

    // Reflection wraps what the request throws; the callers map SSH.NET's own exceptions.
    private static object? Unwrap(Func<object?> call)
    {
        try
        {
            return call();
        }
        catch (TargetInvocationException ex) when (ex.InnerException is { } inner)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(inner).Throw();
            throw;
        }
    }

    private static MethodInfo? Method(string name, params Type[] parameters) =>
        SessionType?.GetMethod(name, parameters) ?? SessionType?.GetInterfaces().Select(i => i.GetMethod(name, parameters)).FirstOrDefault(m => m is not null);
}
