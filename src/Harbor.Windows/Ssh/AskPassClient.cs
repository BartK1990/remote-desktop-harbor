using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Text;
using Harbor.Core.Ssh;

namespace Harbor.Windows.Ssh;

/// <summary>
/// The askpass helper mode: ssh runs the app's exe as <c>SSH_ASKPASS</c>; it asks the running app for the answer over the
/// pipe and prints it on stdout. Shows no UI and never throws. SPEC FR-78, NFR-12, ADR-0057
/// </summary>
[SupportedOSPlatform("windows")]
public static class AskPassClient
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan AnswerTimeout = TimeSpan.FromMinutes(10); // the user may be typing in a dialog

    /// <summary>Whether this process was started by ssh as the askpass helper.</summary>
    public static bool IsAskPassInvocation() =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(SshAskPass.PipeVariable))
        && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(SshAskPass.TokenVariable))
        && Environment.GetEnvironmentVariable("SSH_ASKPASS") is not null;

    /// <summary>0 when the answer was written to stdout, 1 otherwise.</summary>
    public static int Run(string[] args)
    {
        try
        {
            var pipeName = Environment.GetEnvironmentVariable(SshAskPass.PipeVariable);
            var token = Environment.GetEnvironmentVariable(SshAskPass.TokenVariable);
            if (string.IsNullOrEmpty(pipeName) || string.IsNullOrEmpty(token)) return 1;

            return RunAsync(pipeName, new AskPassRequest(token, string.Join(' ', args))).GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            return 1;
        }
    }

    private static async Task<int> RunAsync(string pipeName, AskPassRequest request)
    {
        await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
        using (var connect = new CancellationTokenSource(ConnectTimeout))
        {
            await pipe.ConnectAsync(connect.Token).ConfigureAwait(false);
        }

        using var answer = new CancellationTokenSource(AnswerTimeout);
        await SshAskPass.WriteRequestAsync(pipe, request, answer.Token).ConfigureAwait(false);
        var response = await SshAskPass.ReadResponseAsync(pipe, answer.Token).ConfigureAwait(false);
        if (response is not { Ok: true, Answer: not null }) return 1;

        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(response.Answer + "\n");
        await using var output = Console.OpenStandardOutput();
        await output.WriteAsync(bytes, answer.Token).ConfigureAwait(false);
        await output.FlushAsync(answer.Token).ConfigureAwait(false);
        return 0;
    }
}
