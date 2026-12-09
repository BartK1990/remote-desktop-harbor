namespace Harbor.Core.Ssh;

/// <summary>One entry of a remote folder. SPEC FR-80</summary>
public sealed record RemoteItem(string Name, string FullPath, bool IsDirectory, bool IsSymbolicLink, long Length, DateTime LastWriteUtc, string Permissions);

/// <summary>
/// The remote side of an SFTP copy (implemented over SSH.NET in <c>Harbor.Ssh</c>, faked in tests). Paths are POSIX
/// (<see cref="RemotePath"/>). Connection problems surface as <see cref="IOException"/>, which the copier retries after
/// <see cref="ReconnectAsync"/>; any other exception is final. SPEC FR-80, FR-81, ADR-0057
/// </summary>
public interface IRemoteFileSystem
{
    /// <summary>The item at <paramref name="path"/>, or <c>null</c> when it is missing.</summary>
    Task<RemoteItem?> StatAsync(string path, CancellationToken ct);

    /// <summary>The items of a folder, without <c>.</c> and <c>..</c>.</summary>
    Task<IReadOnlyList<RemoteItem>> ListAsync(string path, CancellationToken ct);

    /// <summary>Opens a file for reading, starting at <paramref name="offset"/>.</summary>
    Task<Stream> OpenReadAsync(string path, long offset, CancellationToken ct);

    /// <summary>Opens a file for writing at its end; creates it when missing.</summary>
    Task<Stream> OpenAppendAsync(string path, CancellationToken ct);

    /// <summary>Creates a folder; no error when it exists.</summary>
    Task CreateDirectoryAsync(string path, CancellationToken ct);

    /// <summary>Renames <paramref name="from"/> to <paramref name="to"/>, replacing an existing file when <paramref name="overwrite"/>.</summary>
    Task RenameAsync(string from, string to, bool overwrite, CancellationToken ct);

    /// <summary>Deletes a file; no error when it is missing.</summary>
    Task DeleteFileAsync(string path, CancellationToken ct);

    /// <summary>Deletes an empty folder.</summary>
    Task DeleteDirectoryAsync(string path, CancellationToken ct);

    /// <summary>Opens the connection again after it dropped.</summary>
    Task ReconnectAsync(CancellationToken ct);
}
