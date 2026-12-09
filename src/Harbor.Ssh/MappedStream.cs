namespace Harbor.Ssh;

/// <summary>
/// An SFTP file stream whose failures are those of <see cref="Harbor.Core.Ssh.IRemoteFileSystem"/>: a dropped connection
/// while reading or writing surfaces as <see cref="IOException"/>, so <see cref="Harbor.Core.Ssh.SftpCopier"/>
/// reconnects and resumes instead of failing the copy (SPEC FR-82). SSH.NET's own stream throws
/// <c>SshConnectionException</c> ("Client not connected."), which is not an <see cref="IOException"/>.
/// </summary>
internal sealed class MappedStream(Stream inner, SftpSession session, string path) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => Guard(() => inner.Length);

    public override long Position
    {
        get => Guard(() => inner.Position);
        set => Guard(() => inner.Position = value);
    }

    public override int Read(byte[] buffer, int offset, int count) => Guard(() => inner.Read(buffer, offset, count));
    public override void Write(byte[] buffer, int offset, int count) => Guard(() => { inner.Write(buffer, offset, count); return 0; });
    public override long Seek(long offset, SeekOrigin origin) => Guard(() => inner.Seek(offset, origin));
    public override void SetLength(long value) => Guard(() => { inner.SetLength(value); return 0; });
    public override void Flush() => Guard(() => { inner.Flush(); return 0; });

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        try
        {
            return await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (session.Map(ex, path) is { } mapped)
        {
            throw mapped;
        }
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        try
        {
            await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (session.Map(ex, path) is { } mapped)
        {
            throw mapped;
        }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async Task FlushAsync(CancellationToken cancellationToken)
    {
        try
        {
            await inner.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (session.Map(ex, path) is { } mapped)
        {
            throw mapped;
        }
    }

    // Closing a stream whose connection is gone must not hide the copy's own error.
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { inner.Dispose(); } catch (Exception ex) when (session.Map(ex, path) is not null) { }
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        try { await inner.DisposeAsync().ConfigureAwait(false); } catch (Exception ex) when (session.Map(ex, path) is not null) { }
        await base.DisposeAsync().ConfigureAwait(false);
    }

    private T Guard<T>(Func<T> call)
    {
        try
        {
            return call();
        }
        catch (Exception ex) when (session.Map(ex, path) is { } mapped)
        {
            throw mapped;
        }
    }
}
