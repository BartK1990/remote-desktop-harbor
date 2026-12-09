using Harbor.Ssh;

namespace Harbor.Ssh.Tests;

// SPEC FR-83, ADR-0060: the byte pumps of Harbor's terminal, without a server.
public class TerminalPumpTests
{
    // Records writes and flushes like the remote shell stream would see them.
    private sealed class RecordingStream : MemoryStream
    {
        public int Flushes;
        public override Task FlushAsync(CancellationToken cancellationToken) { Flushes++; return base.FlushAsync(cancellationToken); }
        public override void Flush() { Flushes++; base.Flush(); }
    }

    [Fact]
    public async Task Copy_moves_all_bytes_in_pieces_and_flushes_each_write()
    {
        var data = Enumerable.Range(0, TerminalPump.BufferSize * 2 + 5).Select(i => (byte)i).ToArray();
        var target = new RecordingStream();
        await TerminalPump.CopyAsync(new MemoryStream(data), target, CancellationToken.None);
        Assert.Equal(data, target.ToArray());
        Assert.True(target.Flushes >= 3);
    }

    [Fact]
    public async Task Size_changes_are_reported_once_each()
    {
        var current = (Cols: 80, Rows: 24);
        var seen = new List<(int, int)>();
        using var cts = new CancellationTokenSource();
        var poll = TerminalPump.PollSizeAsync(() => current, (c, r) => seen.Add((c, r)), TimeSpan.FromMilliseconds(10), cts.Token);
        await Task.Delay(50);
        current = (120, 30);
        await Task.Delay(100);
        cts.Cancel();
        await poll;
        Assert.Equal([(120, 30)], seen);
    }

    [Fact]
    public async Task Run_returns_when_the_remote_output_ends_and_has_copied_everything()
    {
        var input = new BlockingStream();
        var output = new RecordingStream();
        var remote = new DuplexStream(new MemoryStream("hello"u8.ToArray()));
        await TerminalPump.RunAsync(input, output, remote, () => (80, 24), (_, _) => { }, new TaskCompletionSource().Task,
            CancellationToken.None, TimeSpan.FromMilliseconds(10));
        Assert.Equal("hello"u8.ToArray(), output.ToArray());
    }

    [Fact]
    public async Task Run_sends_input_to_the_remote_and_returns_when_the_input_ends()
    {
        var remote = new DuplexStream(new BlockingStream());
        await TerminalPump.RunAsync(new MemoryStream("ls\r"u8.ToArray()), new MemoryStream(), remote, () => (80, 24), (_, _) => { },
            new TaskCompletionSource().Task, CancellationToken.None, TimeSpan.FromMilliseconds(10));
        Assert.Equal("ls\r"u8.ToArray(), remote.Written.ToArray());
    }

    [Fact]
    public async Task Run_forwards_a_size_change_and_stops_on_remote_close()
    {
        var current = (Cols: 80, Rows: 24);
        var resized = new TaskCompletionSource<(int, int)>();
        var closed = new TaskCompletionSource();
        var run = TerminalPump.RunAsync(new BlockingStream(), new MemoryStream(), new DuplexStream(new BlockingStream()), () => current,
            (c, r) => resized.TrySetResult((c, r)), closed.Task, CancellationToken.None, TimeSpan.FromMilliseconds(10));
        await Task.Delay(50);
        current = (100, 40);
        Assert.Equal((100, 40), await resized.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        closed.SetResult();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }

    // Reads block until cancelled (an idle console).
    private sealed class BlockingStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) { }
    }

    // Reads from one stream, records writes in another (like a shell channel).
    private sealed class DuplexStream(Stream readFrom) : Stream
    {
        public MemoryStream Written { get; } = new();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => readFrom.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => readFrom.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => Written.Write(buffer, offset, count);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) { Written.Write(buffer.Span); return ValueTask.CompletedTask; }
    }
}
