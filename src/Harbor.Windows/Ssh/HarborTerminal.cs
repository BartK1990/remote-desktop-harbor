using System.IO.Pipes;
using System.Runtime.Versioning;
using Harbor.Core.Ssh;
using Harbor.Ssh;

namespace Harbor.Windows.Ssh;

/// <summary>
/// Harbor's terminal process (the app's exe started with <see cref="SshTerminalProtocol"/> variables): opens a console,
/// fetches the connection from the running app over the current-user-only pipe, signs in with SSH.NET and joins the
/// console to the shell. The secret is never printed or logged. SPEC FR-83, NFR-12, ADR-0060
/// </summary>
[SupportedOSPlatform("windows")]
public static class HarborTerminal
{
    private static readonly TimeSpan FetchTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(30);

    /// <summary>Whether this process was started to be Harbor's terminal.</summary>
    public static bool IsTerminalInvocation() =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(SshTerminalProtocol.PipeVariable))
        && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(SshTerminalProtocol.TokenVariable));

    /// <summary>Runs the terminal until the session ends. 0 when a shell was opened, 1 otherwise.</summary>
    public static int Run()
    {
        var pipeName = Environment.GetEnvironmentVariable(SshTerminalProtocol.PipeVariable);
        var token = Environment.GetEnvironmentVariable(SshTerminalProtocol.TokenVariable);
        // Not for any process this one starts.
        Environment.SetEnvironmentVariable(SshTerminalProtocol.PipeVariable, null);
        Environment.SetEnvironmentVariable(SshTerminalProtocol.TokenVariable, null);
        if (string.IsNullOrEmpty(pipeName) || string.IsNullOrEmpty(token)) return 1;

        TerminalConsole console;
        try
        {
            console = TerminalConsole.Open();
        }
        catch (Exception)
        {
            return 1;
        }

        using (console)
        {
            var opened = false;
            try
            {
                opened = RunAsync(console, pipeName, token).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                console.Write($"\r\nCould not connect: {ex.Message}\r\n");
            }

            WaitForKey(console);
            return opened ? 0 : 1;
        }
    }

    private static async Task<bool> RunAsync(TerminalConsole console, string pipeName, string token)
    {
        var launch = await FetchAsync(pipeName, token).ConfigureAwait(false)
            ?? throw new IOException("Harbor did not hand over the connection (the request expired or was refused).");
        console.SetTitle(launch.Title);
        console.Write($"Connecting to {launch.UserName}@{launch.Host}…\r\n");

        var target = new SshTarget(launch.Host, launch.Port, launch.UserName, new SshOptions(launch.Authentication, launch.KeyFile), launch.Secret);
        using var session = await SshTerminalSession.ConnectAsync(target, launch.KnownHostsFiles, (prompt, echo) =>
        {
            console.Write(prompt.EndsWith(' ') ? prompt : prompt + " ");
            return console.ReadLine(echo);
        }, CancellationToken.None).ConfigureAwait(false);

        console.Write("\u001b[2J\u001b[H"); // the shell starts on a clean screen
        await session.RunAsync(console.Input, console.Output, () => console.Size, CancellationToken.None).ConfigureAwait(false);
        return true;
    }

    private static async Task<SshTerminalLaunch?> FetchAsync(string pipeName, string token)
    {
        await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
        using var timeout = new CancellationTokenSource(FetchTimeout);
        await pipe.ConnectAsync(timeout.Token).ConfigureAwait(false);
        await SshTerminalProtocol.WriteRequestAsync(pipe, new SshTerminalRequest(token), timeout.Token).ConfigureAwait(false);
        var response = await SshTerminalProtocol.ReadResponseAsync(pipe, timeout.Token).ConfigureAwait(false);
        return response is { Ok: true } ? response.Launch : null;
    }

    private static void WaitForKey(TerminalConsole console)
    {
        try
        {
            console.Write("\r\n[Connection closed. Press any key to close this window.]");
            console.DiscardInput();
            using var timeout = new CancellationTokenSource(CloseWait);
            var buffer = new byte[16];
            console.Input.ReadAsync(buffer, timeout.Token).AsTask().GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // Timed out or the console is gone: close.
        }
    }
}
