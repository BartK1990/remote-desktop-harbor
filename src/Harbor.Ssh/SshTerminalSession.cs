using Harbor.Core.Ssh;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace Harbor.Ssh;

/// <summary>
/// An interactive shell over SSH.NET for Harbor's own terminal: signs in to a host whose key the known hosts files hold,
/// requests an <c>xterm-256color</c> pseudo-terminal and pumps bytes between it and a console (any pair of streams).
/// OS-neutral; the console itself lives in <c>Harbor.Windows</c>. SPEC FR-82, FR-79, NFR-12, ADR-0058
/// </summary>
public sealed class SshTerminalSession : IDisposable
{
    private const int ShellBufferSize = 64 * 1024;

    private readonly SshClient client;
    private ShellStream? shell;

    private SshTerminalSession(SshClient client) => this.client = client;

    /// <summary>
    /// Connects and signs in. Only a host key that <paramref name="knownHostsFiles"/> list as known for the host is accepted;
    /// anything else aborts with <see cref="SshSignInException"/> (the app asked the user before starting the terminal,
    /// SPEC FR-79). Keyboard-interactive prompts that the stored password does not answer go to
    /// <paramref name="ask"/> (prompt text, whether the answer is echoed); a <c>null</c> answer leaves the prompt empty.
    /// Problems reaching the server surface as <see cref="IOException"/>.
    /// </summary>
    public static async Task<SshTerminalSession> ConnectAsync(SshTarget target, IReadOnlyList<string> knownHostsFiles,
        Func<string, bool, string?> ask, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(knownHostsFiles);
        ArgumentNullException.ThrowIfNull(ask);

        var known = KnownHosts.Load(knownHostsFiles);
        var info = SshConnectionFactory.Create(target);
        SshHostKeyReader.PreferHostKeyTypes(info.HostKeyAlgorithms, known.KeyTypesFor(target.Host, target.Port));
        foreach (var method in info.AuthenticationMethods.OfType<KeyboardInteractiveAuthenticationMethod>())
        {
            method.AuthenticationPrompt += (_, e) =>
            {
                foreach (var prompt in e.Prompts)
                {
                    if (prompt.Response is null) prompt.Response = ask(prompt.Request, prompt.IsEchoed);
                }
            };
        }

        var client = new SshClient(info) { KeepAliveInterval = TimeSpan.FromSeconds(30) };
        var rejected = false;
        client.HostKeyReceived += (_, e) =>
        {
            e.CanTrust = known.Check(target.Host, target.Port, e.HostKeyName, e.HostKey).Status == HostKeyStatus.Known;
            rejected |= !e.CanTrust;
        };
        var session = new SshTerminalSession(client);
        try
        {
            await client.ConnectAsync(ct).ConfigureAwait(false);
            return session;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            session.Dispose();
            if (rejected) throw new SshSignInException($"The host key of {SshCommandLine.HostForSsh(target.Host)} is not a known one.", ex);
            throw Map(ex, target);
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    private static Exception Map(Exception ex, SshTarget target) => ex switch
    {
        SshAuthenticationException => new SshSignInException($"{target.UserName}@{SshCommandLine.HostForSsh(target.Host)} refused the sign-in (wrong password or key?).", ex),
        SshException or System.Net.Sockets.SocketException or TimeoutException or InvalidOperationException =>
            new IOException($"Cannot reach {SshCommandLine.HostForSsh(target.Host)}:{target.Port}: {ex.Message}", ex),
        _ => ex,
    };

    /// <summary>
    /// Opens the shell sized <paramref name="size"/> and runs until the channel closes or <paramref name="consoleInput"/>
    /// ends. The window size is polled every 250 ms and forwarded when it changes.
    /// </summary>
    public async Task RunAsync(Stream consoleInput, Stream consoleOutput, Func<(int Cols, int Rows)> size, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consoleInput);
        ArgumentNullException.ThrowIfNull(consoleOutput);
        ArgumentNullException.ThrowIfNull(size);

        var (cols, rows) = size();
        shell = client.CreateShellStream("xterm-256color", (uint)Math.Max(1, cols), (uint)Math.Max(1, rows), 0, 0, ShellBufferSize);
        var stream = shell;
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        stream.Closed += (_, _) => closed.TrySetResult();
        client.ErrorOccurred += (_, _) => closed.TrySetResult();

        await TerminalPump.RunAsync(consoleInput, consoleOutput, stream, size, (c, r) => stream.ChangeWindowSize((uint)c, (uint)r, 0, 0),
            closed.Task, ct).ConfigureAwait(false);
    }

    public void Dispose()
    {
        shell?.Dispose();
        try { if (client.IsConnected) client.Disconnect(); } catch (Exception) { /* gone already */ }
        client.Dispose();
    }
}

/// <summary>The byte pumps of Harbor's terminal, on plain streams so they are testable without a server. SPEC FR-82, ADR-0058</summary>
internal static class TerminalPump
{
    internal const int BufferSize = 16 * 1024;
    internal static readonly TimeSpan SizePollInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Runs the three pumps until the remote ends (<paramref name="remote"/> reads 0 or <paramref name="remoteClosed"/>
    /// completes), the input ends or <paramref name="ct"/> is cancelled; the others are then stopped.
    /// </summary>
    internal static async Task RunAsync(Stream input, Stream output, Stream remote, Func<(int Cols, int Rows)> size,
        Action<int, int> resize, Task remoteClosed, CancellationToken ct, TimeSpan? pollInterval = null)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var inputTask = Task.Run(() => CopyAsync(input, remote, stop.Token), CancellationToken.None);
        var outputTask = Task.Run(() => CopyAsync(remote, output, stop.Token), CancellationToken.None);
        var sizeTask = PollSizeAsync(size, resize, pollInterval ?? SizePollInterval, stop.Token);
        try
        {
            await Task.WhenAny(inputTask, outputTask, remoteClosed).ConfigureAwait(false);
            // Output still queued when the channel closes is written before stopping.
            if (remoteClosed.IsCompleted && !outputTask.IsCompleted)
                await Task.WhenAny(outputTask, Task.Delay(500, CancellationToken.None)).ConfigureAwait(false);
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
        }

        foreach (var task in new[] { sizeTask, outputTask, inputTask })
        {
            try
            {
                await task.WaitAsync(TimeSpan.FromSeconds(1), CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or ObjectDisposedException or IOException)
            {
                // Stopped, or blocked in a read that dies with the process.
            }
        }

        ct.ThrowIfCancellationRequested();
    }

    /// <summary>Copies <paramref name="source"/> to <paramref name="target"/> in 16 KiB pieces, flushing after each write; returns at end of source.</summary>
    internal static async Task CopyAsync(Stream source, Stream target, CancellationToken ct)
    {
        var buffer = new byte[BufferSize];
        while (!ct.IsCancellationRequested)
        {
            var read = await source.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (read == 0) return;
            await target.WriteAsync(buffer.AsMemory(0, read), CancellationToken.None).ConfigureAwait(false);
            await target.FlushAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Calls <paramref name="resize"/> whenever <paramref name="size"/> differs from the last size seen.</summary>
    internal static async Task PollSizeAsync(Func<(int Cols, int Rows)> size, Action<int, int> resize, TimeSpan interval, CancellationToken ct)
    {
        var last = size();
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                var now = size();
                if (now == last || now.Cols <= 0 || now.Rows <= 0) continue;
                last = now;
                resize(now.Cols, now.Rows);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped.
        }
    }
}
