using System.ComponentModel;
using System.Runtime.Versioning;
using System.Text;
using Harbor.Windows.Interop;
using Microsoft.Win32.SafeHandles;

namespace Harbor.Windows.Ssh;

/// <summary>
/// The console of Harbor's terminal process, set up as a terminal: UTF-8, virtual terminal processing on output and
/// virtual terminal input without line editing, echo or Ctrl+C handling, so every key reaches the server. The process
/// starts without std handles (a GUI-subsystem exe), so <c>AllocConsole</c> opens the window and the streams are opened
/// on <c>CONIN$</c> / <c>CONOUT$</c>. Modes are restored on dispose. SPEC FR-83, ADR-0060
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class TerminalConsole : IDisposable
{
    private readonly SafeFileHandle inputHandle;
    private readonly SafeFileHandle outputHandle;
    private readonly uint originalInputMode;
    private readonly uint originalOutputMode;
    private readonly FileStream outputStream;
    private bool disposed;

    private TerminalConsole(SafeFileHandle input, SafeFileHandle output)
    {
        inputHandle = input;
        outputHandle = output;
        NativeMethods.GetConsoleMode(input, out originalInputMode);
        NativeMethods.GetConsoleMode(output, out originalOutputMode);
        outputStream = new FileStream(output, FileAccess.Write, 1, isAsync: false);
        Input = new ConsoleInputStream(input);
        Output = outputStream;
        SetTerminalModes();
    }

    /// <summary>Keys as UTF-8 bytes (VT sequences for special keys); reads can be cancelled.</summary>
    public Stream Input { get; }

    /// <summary>UTF-8 text and VT sequences for the console.</summary>
    public Stream Output { get; }

    /// <summary>Opens a console window for this process and sets it up. Throws <see cref="Win32Exception"/> when there is none.</summary>
    public static TerminalConsole Open()
    {
        NativeMethods.AllocConsole(); // fails harmlessly when the process already has a console
        NativeMethods.SetConsoleOutputCP(65001);
        NativeMethods.SetConsoleCP(65001);
        var input = NativeMethods.CreateFile("CONIN$", NativeMethods.GENERIC_READ | NativeMethods.GENERIC_WRITE,
            NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE, 0, NativeMethods.OPEN_EXISTING, 0, 0);
        var output = NativeMethods.CreateFile("CONOUT$", NativeMethods.GENERIC_READ | NativeMethods.GENERIC_WRITE,
            NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE, 0, NativeMethods.OPEN_EXISTING, 0, 0);
        if (input.IsInvalid || output.IsInvalid)
        {
            var error = new Win32Exception();
            input.Dispose();
            output.Dispose();
            throw error;
        }

        return new TerminalConsole(input, output);
    }

    /// <summary>The visible window in characters (not the scroll-back buffer).</summary>
    public (int Cols, int Rows) Size =>
        NativeMethods.GetConsoleScreenBufferInfo(outputHandle, out var info)
            ? (info.Window.Right - info.Window.Left + 1, info.Window.Bottom - info.Window.Top + 1)
            : (80, 24);

    public void SetTitle(string title) => NativeMethods.SetConsoleTitle(title);

    /// <summary>Writes text (UTF-8) to the console.</summary>
    public void Write(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        outputStream.Write(bytes, 0, bytes.Length);
        outputStream.Flush();
    }

    /// <summary>Drops keys typed but not read yet.</summary>
    public void DiscardInput() => NativeMethods.FlushConsoleInputBuffer(inputHandle);

    /// <summary>
    /// Reads one line in the console's line mode (editing, Enter ends it); <paramref name="echo"/> false for a password or
    /// code. <c>null</c> when the console cannot be read. The terminal modes are back afterwards.
    /// </summary>
    public unsafe string? ReadLine(bool echo)
    {
        NativeMethods.SetConsoleMode(inputHandle, NativeMethods.ENABLE_PROCESSED_INPUT | NativeMethods.ENABLE_LINE_INPUT
            | (echo ? NativeMethods.ENABLE_ECHO_INPUT : 0) | NativeMethods.ENABLE_EXTENDED_FLAGS);
        var buffer = new char[1024];
        try
        {
            uint read;
            fixed (char* p = buffer)
            {
                if (!NativeMethods.ReadConsole(inputHandle, p, (uint)buffer.Length, out read, 0)) return null;
            }

            if (!echo) Write("\r\n");
            return new string(buffer, 0, (int)read).TrimEnd('\r', '\n');
        }
        finally
        {
            Array.Clear(buffer);
            SetTerminalModes();
        }
    }

    private void SetTerminalModes()
    {
        const uint output = NativeMethods.ENABLE_PROCESSED_OUTPUT | NativeMethods.ENABLE_VIRTUAL_TERMINAL_PROCESSING;
        if (!NativeMethods.SetConsoleMode(outputHandle, output | NativeMethods.DISABLE_NEWLINE_AUTO_RETURN))
        {
            NativeMethods.SetConsoleMode(outputHandle, output); // older consoles lack DISABLE_NEWLINE_AUTO_RETURN
        }

        // No line input, echo, processed input (Ctrl+C), window or mouse input: the server handles all of it.
        NativeMethods.SetConsoleMode(inputHandle, NativeMethods.ENABLE_VIRTUAL_TERMINAL_INPUT | NativeMethods.ENABLE_EXTENDED_FLAGS);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        NativeMethods.SetConsoleMode(inputHandle, originalInputMode);
        NativeMethods.SetConsoleMode(outputHandle, originalOutputMode);
        outputStream.Dispose();
        inputHandle.Dispose();
    }

    /// <summary>
    /// Console keys as UTF-8. Waits on the console handle in 100 ms steps so a read can be cancelled (a blocking read would
    /// swallow the key press that closes the window); only key presses with a character are read, other events are dropped.
    /// </summary>
    private sealed class ConsoleInputStream(SafeFileHandle handle) : Stream
    {
        private readonly Encoder encoder = Encoding.UTF8.GetEncoder();
        private readonly char[] charBuffer = new char[256];
        private byte[] pending = [];
        private int pendingOffset;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => ReadCore(buffer.AsSpan(offset, count), CancellationToken.None);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            new(Task.Run(() =>
            {
                var piece = new byte[Math.Min(buffer.Length, 4096)];
                var read = ReadCore(piece, cancellationToken);
                piece.AsSpan(0, read).CopyTo(buffer.Span);
                return read;
            }, cancellationToken));

        private unsafe int ReadCore(Span<byte> destination, CancellationToken ct)
        {
            if (destination.IsEmpty) return 0;
            while (true)
            {
                if (pendingOffset < pending.Length)
                {
                    var n = Math.Min(destination.Length, pending.Length - pendingOffset);
                    pending.AsSpan(pendingOffset, n).CopyTo(destination);
                    pendingOffset += n;
                    return n;
                }

                ct.ThrowIfCancellationRequested();
                if (NativeMethods.WaitForSingleObject(handle, 100) != NativeMethods.WAIT_OBJECT_0) continue;

                NativeMethods.INPUT_RECORD record;
                if (!NativeMethods.PeekConsoleInput(handle, &record, 1, out var peeked)) return 0;
                if (peeked == 0) continue;
                if (record.EventType != NativeMethods.KEY_EVENT || record.KeyDown == 0 || record.UnicodeChar == '\0')
                {
                    NativeMethods.ReadConsoleInput(handle, &record, 1, out _); // key-up, focus, resize, …
                    continue;
                }

                uint read;
                fixed (char* chars = charBuffer)
                {
                    if (!NativeMethods.ReadConsole(handle, chars, (uint)charBuffer.Length, out read, 0) || read == 0) return 0;
                }

                var text = new ReadOnlySpan<char>(charBuffer, 0, (int)read);
                var bytes = new byte[Encoding.UTF8.GetMaxByteCount(text.Length)];
                var written = encoder.GetBytes(text, bytes, flush: false);
                pending = bytes[..written];
                pendingOffset = 0;
            }
        }
    }
}
