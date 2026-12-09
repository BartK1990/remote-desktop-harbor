using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Harbor.Core.Ssh;

namespace Harbor.Windows.Ssh;

/// <summary>
/// Opens Harbor's own SSH terminal: starts the app's exe as a console process (a new console window) and hands it the
/// connection, secret included, over a one-shot named pipe open to the current user only, with a one-time token in the
/// child's environment. Nothing secret is on a command line, in the environment or on disk. SPEC FR-83, NFR-12, ADR-0060
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class HarborTerminalLauncher(string exePath, Action<Exception>? onError = null)
{
    private static readonly TimeSpan HandOffLifetime = TimeSpan.FromMinutes(2);

    /// <summary>Starts the terminal; the session completes when its process exits.</summary>
    public Task<ISshSession> LaunchAsync(SshTerminalLaunch launch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(launch);
        cancellationToken.ThrowIfCancellationRequested();

        var token = SshAskPass.NewToken();
        var pipeName = SshTerminalProtocol.NewPipeName();
        var server = new HandOffServer(pipeName, token, launch, HandOffLifetime, onError);

        // A WinExe has no console, so the child calls AllocConsole itself (HarborTerminal.Run), which opens the window.
        var startInfo = new ProcessStartInfo(exePath) { UseShellExecute = false, CreateNoWindow = false };
        var environment = startInfo.Environment;
        foreach (var name in new[] { "SSH_ASKPASS", "SSH_ASKPASS_REQUIRE", SshAskPass.PipeVariable, SshAskPass.TokenVariable })
            environment.Remove(name);
        environment[SshTerminalProtocol.PipeVariable] = pipeName;
        environment[SshTerminalProtocol.TokenVariable] = token;

        Process process;
        try
        {
            process = Process.Start(startInfo) ?? throw new InvalidOperationException("The SSH terminal did not start.");
        }
        catch
        {
            server.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw;
        }

        return Task.FromResult<ISshSession>(new TerminalSession(process, server));
    }

    private sealed class TerminalSession : ISshSession
    {
        private readonly Task exited;

        public TerminalSession(Process process, HandOffServer server) => exited = WatchAsync(process, server);

        public bool HandsOverPassword => true;

        public Task WaitForExitAsync(CancellationToken cancellationToken = default) => exited.WaitAsync(cancellationToken);

        private static async Task WatchAsync(Process process, HandOffServer server)
        {
            try
            {
                await process.WaitForExitAsync().ConfigureAwait(false);
            }
            finally
            {
                process.Dispose();
                await server.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Serves the launch to exactly one request that presents the right token, then stops; a request with another token
    /// gets a refusal and the server goes on until the lifetime ends.
    /// </summary>
    private sealed class HandOffServer : IAsyncDisposable
    {
        private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(10);

        private readonly string pipeName;
        private readonly byte[] token;
        private readonly SshTerminalLaunch launch;
        private readonly Action<Exception>? onError;
        private readonly CancellationTokenSource stop = new();
        private readonly Task loop;

        public HandOffServer(string pipeName, string token, SshTerminalLaunch launch, TimeSpan lifetime, Action<Exception>? onError)
        {
            this.pipeName = pipeName;
            this.token = Encoding.UTF8.GetBytes(token);
            this.launch = launch;
            this.onError = onError;
            stop.CancelAfter(lifetime);
            var first = CurrentUserPipe.Create(pipeName); // exists before the child starts
            loop = Task.Run(() => RunAsync(first));
        }

        public async ValueTask DisposeAsync()
        {
            await stop.CancelAsync().ConfigureAwait(false);
            try
            {
                await loop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Stopped.
            }

            stop.Dispose();
        }

        private async Task RunAsync(NamedPipeServerStream pipe)
        {
            var cancel = stop.Token;
            while (!cancel.IsCancellationRequested)
            {
                var served = false;
                try
                {
                    await using (pipe)
                    {
                        await pipe.WaitForConnectionAsync(cancel).ConfigureAwait(false);
                        served = await ServeAsync(pipe, cancel).ConfigureAwait(false);
                        try
                        {
                            pipe.WaitForPipeDrain();
                            pipe.Disconnect();
                        }
                        catch (IOException)
                        {
                            // The client left already.
                        }
                    }
                }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or OperationCanceledException)
                {
                    onError?.Invoke(ex);
                }

                if (served || cancel.IsCancellationRequested) return;
                try
                {
                    pipe = CurrentUserPipe.Create(pipeName);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    onError?.Invoke(ex);
                    return;
                }
            }
        }

        private async Task<bool> ServeAsync(NamedPipeServerStream pipe, CancellationToken cancel)
        {
            SshTerminalRequest? request;
            using (var read = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                read.CancelAfter(ReadTimeout);
                request = await SshTerminalProtocol.ReadRequestAsync(pipe, read.Token).ConfigureAwait(false);
            }

            var valid = request is not null && CryptographicOperations.FixedTimeEquals(token, Encoding.UTF8.GetBytes(request.Token));
            await SshTerminalProtocol.WriteResponseAsync(pipe, new SshTerminalResponse(valid, valid ? launch : null), cancel).ConfigureAwait(false);
            await pipe.FlushAsync(cancel).ConfigureAwait(false);
            return valid;
        }
    }
}
