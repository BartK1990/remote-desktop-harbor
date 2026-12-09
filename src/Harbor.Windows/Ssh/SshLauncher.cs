using System.Diagnostics;
using System.Runtime.Versioning;
using Harbor.Core.Ssh;

namespace Harbor.Windows.Ssh;

/// <summary>
/// Starts <c>ssh.exe</c> in its own console window. From OpenSSH 8.4 the stored password / passphrase (and any other
/// prompt) is handed over through <c>SSH_ASKPASS</c> with <c>SSH_ASKPASS_REQUIRE=force</c>: ssh runs the app's exe in
/// helper mode, which asks this process over a named pipe (<see cref="AskPassServer"/>). The secret is never on a command
/// line or in the environment. Older clients ask in the console. SPEC FR-79, NFR-12, ADR-0059
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SshLauncher(string? configuredClientPath, string askPassExecutable, Action<Exception>? onError = null) : ISshLauncher
{
    private static readonly TimeSpan AskPassLifetime = TimeSpan.FromMinutes(2);

    public Task<ISshSession> LaunchAsync(SshLaunchRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var ssh = SshClientLocator.Find(configuredClientPath);
        var useAskPass = SshCommandLine.SupportsAskPassRequire(SshClientLocator.ReadVersion(ssh));

        // A WinExe has no console, so a child started without CreateNoWindow gets a new console window of its own.
        var startInfo = new ProcessStartInfo(ssh) { UseShellExecute = false, CreateNoWindow = false };
        foreach (var argument in SshCommandLine.Arguments(request.Spec)) startInfo.ArgumentList.Add(argument);

        var environment = startInfo.Environment;
        AskPassServer? server = null;
        if (useAskPass)
        {
            var token = SshAskPass.NewToken();
            var pipeName = SshAskPass.NewPipeName();
            server = new AskPassServer(pipeName, new AskPassSession(token, request.Secret, request.AskUser), AskPassLifetime, onError);
            environment["SSH_ASKPASS"] = askPassExecutable;
            environment["SSH_ASKPASS_REQUIRE"] = "force";
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))) environment["DISPLAY"] = "localhost:0"; // some builds insist on it
            environment[SshAskPass.PipeVariable] = pipeName;
            environment[SshAskPass.TokenVariable] = token;
        }
        else
        {
            foreach (var name in new[] { "SSH_ASKPASS", "SSH_ASKPASS_REQUIRE", SshAskPass.PipeVariable, SshAskPass.TokenVariable })
                environment.Remove(name);
        }

        Process process;
        try
        {
            process = Process.Start(startInfo) ?? throw new InvalidOperationException("ssh.exe did not start.");
        }
        catch
        {
            if (server is not null) server.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw;
        }

        return Task.FromResult<ISshSession>(new SshSession(process, server, useAskPass));
    }

    private sealed class SshSession : ISshSession
    {
        private readonly Task exited;

        public SshSession(Process process, AskPassServer? server, bool handsOverPassword)
        {
            HandsOverPassword = handsOverPassword;
            exited = WatchAsync(process, server);
        }

        public bool HandsOverPassword { get; }

        public Task WaitForExitAsync(CancellationToken cancellationToken = default) => exited.WaitAsync(cancellationToken);

        private static async Task WatchAsync(Process process, AskPassServer? server)
        {
            try
            {
                await process.WaitForExitAsync().ConfigureAwait(false);
            }
            finally
            {
                process.Dispose();
                if (server is not null) await server.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
