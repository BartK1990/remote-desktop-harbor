using Harbor.Core.Ssh;

namespace Harbor.Ssh;

/// <summary>
/// Where and how to connect for SFTP. <paramref name="Secret"/> is the password, or the key passphrase for a private
/// key; it is never part of <see cref="ToString"/>. <paramref name="UserProfileDirectory"/> overrides the profile that
/// holds <c>.ssh</c> for <see cref="SshAuthentication.Agent"/> (default: the current user's). SPEC FR-77, ADR-0057
/// </summary>
public sealed record SshTarget(string Host, int Port, string UserName, SshOptions Options, string? Secret, string? UserProfileDirectory = null)
{
    /// <summary>Describes the target without the secret.</summary>
    public override string ToString() => $"{UserName}@{Host}:{Port}";
}
