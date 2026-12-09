using Harbor.Core.Rdp;

namespace Harbor.Core.Ssh;

/// <summary>
/// What to start ssh for: the spec, the stored secret (password or key passphrase, if any) and the callback that asks the
/// user for anything else ssh prompts for. SPEC FR-78, NFR-12, ADR-0057
/// </summary>
public sealed record SshLaunchRequest(SshLaunchSpec Spec, string? Secret, Func<string, Task<string?>> AskUser)
{
    public override string ToString() => $"SshLaunchRequest {{ Spec = {Spec} }}"; // keeps the secret out of any accidental log
}

/// <summary>A running ssh client. Completes when ssh exits.</summary>
public interface ISshSession : IRdpSession
{
    /// <summary>
    /// Whether the stored secret and prompts go through <c>SSH_ASKPASS</c>. <c>false</c> for a client older than 8.4,
    /// which asks in its console window instead.
    /// </summary>
    bool HandsOverPassword { get; }
}

/// <summary>Starts <c>ssh.exe</c> in its own console window. SPEC FR-78, ADR-0057</summary>
public interface ISshLauncher
{
    Task<ISshSession> LaunchAsync(SshLaunchRequest request, CancellationToken cancellationToken = default);
}
