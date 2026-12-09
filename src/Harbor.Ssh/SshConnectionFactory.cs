using Harbor.Core.Ssh;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace Harbor.Ssh;

/// <summary>Builds SSH.NET connection settings from an <see cref="SshTarget"/>. SPEC FR-77, FR-80, ADR-0057</summary>
public static class SshConnectionFactory
{
    /// <summary>The key files tried for <see cref="SshAuthentication.Agent"/>, in order.</summary>
    internal static readonly string[] DefaultKeyFiles = ["id_ed25519", "id_ecdsa", "id_rsa"];

    /// <summary>How long connecting and signing in may take.</summary>
    internal static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Connection settings for the target. Throws <see cref="FileNotFoundException"/> or <see cref="SshSignInException"/> for unusable keys.</summary>
    public static ConnectionInfo Create(SshTarget target)
    {
        var host = SshCommandLine.HostForSsh(target.Host);
        var methods = CreateMethods(target);
        return new ConnectionInfo(host, target.Port, target.UserName, methods.ToArray()) { Timeout = ConnectTimeout };
    }

    /// <summary>The authentication methods for the target, without a server.</summary>
    internal static IReadOnlyList<AuthenticationMethod> CreateMethods(SshTarget target) =>
        target.Options.Authentication switch
        {
            SshAuthentication.PrivateKey => [PrivateKeyMethod(target)],
            SshAuthentication.Agent => [AgentMethod(target)],
            _ => PasswordMethods(target.UserName, target.Secret),
        };

    internal static IReadOnlyList<AuthenticationMethod> PasswordMethods(string user, string? secret)
    {
        var password = secret ?? "";
        var interactive = new KeyboardInteractiveAuthenticationMethod(user);
        interactive.AuthenticationPrompt += (_, e) =>
        {
            foreach (var prompt in e.Prompts)
            {
                if (prompt.Request.Contains("password", StringComparison.OrdinalIgnoreCase)) prompt.Response = password;
            }
        };
        return [new PasswordAuthenticationMethod(user, password), interactive];
    }

    internal static PrivateKeyAuthenticationMethod PrivateKeyMethod(SshTarget target)
    {
        var path = target.Options.KeyFile;
        if (string.IsNullOrWhiteSpace(path)) throw new SshSignInException("No private key file is set for this entry.");
        if (!File.Exists(path)) throw new FileNotFoundException($"The private key file '{path}' does not exist.", path);
        return new PrivateKeyAuthenticationMethod(target.UserName, LoadKey(path, target.Secret));
    }

    internal static PrivateKeyAuthenticationMethod AgentMethod(SshTarget target)
    {
        var profile = target.UserProfileDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var sshDir = Path.Combine(profile, ".ssh");
        var keys = new List<PrivateKeyFile>();
        foreach (var name in DefaultKeyFiles)
        {
            var file = Path.Combine(sshDir, name);
            if (!File.Exists(file)) continue;
            try
            {
                keys.Add(LoadKey(file, target.Secret));
            }
            catch (Exception ex) when (ex is SshSignInException or IOException or UnauthorizedAccessException)
            {
                // Unusable here (encrypted with another passphrase, unsupported format): try the next one.
            }
        }

        if (keys.Count == 0)
        {
            throw new SshSignInException($"No usable key in {sshDir}; the file explorer cannot use the SSH agent.");
        }

        return new PrivateKeyAuthenticationMethod(target.UserName, keys.ToArray());
    }

    private static PrivateKeyFile LoadKey(string path, string? secret)
    {
        try
        {
            return new PrivateKeyFile(path, string.IsNullOrEmpty(secret) ? null : secret);
        }
        catch (Exception ex) when (ex is SshPassPhraseNullOrEmptyException or InvalidOperationException or SshException or NotSupportedException or FormatException or ArgumentException)
        {
            var reason = ex is SshPassPhraseNullOrEmptyException
                ? "it is protected by a passphrase; enter it as the entry's password"
                : "the passphrase is wrong or the key format is not supported";
            throw new SshSignInException($"The private key '{path}' cannot be used: {reason}.", ex);
        }
    }
}
