using System.IO.Pipes;
using System.Runtime.Versioning;
using Harbor.Core.Ssh;

namespace Harbor.Windows.Ssh;

/// <summary>
/// The app's side of the <c>SSH_ASKPASS</c> hand-off: a named pipe open to the current user only that answers the askpass
/// helper's requests through an <see cref="AskPassSession"/>. Lives for one ssh launch. The answer is never logged.
/// SPEC FR-79, NFR-12, ADR-0059
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class AskPassServer : IAsyncDisposable
{
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(10);

    private readonly string pipeName;
    private readonly AskPassSession session;
    private readonly Action<Exception>? onError;
    private readonly CancellationTokenSource stop = new();
    private readonly Task loop;

    public AskPassServer(string pipeName, AskPassSession session, TimeSpan lifetime, Action<Exception>? onError)
    {
        ArgumentException.ThrowIfNullOrEmpty(pipeName);
        ArgumentNullException.ThrowIfNull(session);
        this.pipeName = pipeName;
        this.session = session;
        this.onError = onError;
        stop.CancelAfter(lifetime);
        // The first instance exists before the constructor returns, so ssh never finds the pipe missing.
        var first = CreatePipe();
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

    private NamedPipeServerStream CreatePipe() => CurrentUserPipe.Create(pipeName);

    private async Task RunAsync(NamedPipeServerStream pipe)
    {
        var token = stop.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                await using (pipe)
                {
                    await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                    await ServeAsync(pipe, token).ConfigureAwait(false);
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
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or OperationCanceledException)
            {
                onError?.Invoke(ex);
            }

            if (token.IsCancellationRequested) return;
            try
            {
                pipe = CreatePipe();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                onError?.Invoke(ex);
                return; // no pipe, no hand-off: ssh then fails its prompt
            }
        }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken token)
    {
        AskPassRequest? request;
        using (var read = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            read.CancelAfter(ReadTimeout);
            request = await SshAskPass.ReadRequestAsync(pipe, read.Token).ConfigureAwait(false);
        }

        string? answer = null;
        if (request is not null) answer = await session.AnswerAsync(request).ConfigureAwait(false);
        await SshAskPass.WriteResponseAsync(pipe, new AskPassResponse(answer is not null, answer), token).ConfigureAwait(false);
        await pipe.FlushAsync(token).ConfigureAwait(false);
    }
}

/// <summary>A named pipe open to the current Windows user only, shared by the askpass and the terminal hand-offs. SPEC FR-79, FR-83, NFR-12</summary>
[SupportedOSPlatform("windows")]
internal static class CurrentUserPipe
{
    /// <summary>A one-connection server instance of <paramref name="pipeName"/> that only the current user's SID may open.</summary>
    internal static NamedPipeServerStream Create(string pipeName)
    {
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("The current user's SID is not known.");
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
        // The ACL is what limits the pipe to this user. .NET refuses CurrentUserOnly together with an explicit
        // PipeSecurity; the clients still open it with CurrentUserOnly, so they only talk to a pipe this user owns.
        return NamedPipeServerStreamAcl.Create(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 0, 0, security);
    }
}
