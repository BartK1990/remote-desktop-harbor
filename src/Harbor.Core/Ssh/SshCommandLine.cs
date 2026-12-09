using System.Globalization;
using System.Text.RegularExpressions;

namespace Harbor.Core.Ssh;

/// <summary>What <c>ssh.exe</c> is started for. SPEC FR-78</summary>
public sealed record SshLaunchSpec(string Host, int Port, string? UserName, SshOptions Options, IReadOnlyList<string> KnownHostsFiles);

/// <summary>
/// Builds the <c>ssh.exe</c> arguments (pure, OS-neutral). A password is never part of them: it goes through
/// <c>SSH_ASKPASS</c> (<see cref="SshAskPass"/>). SPEC FR-78, NFR-12, ADR-0057
/// </summary>
public static partial class SshCommandLine
{
    /// <summary>The first OpenSSH version that honours <c>SSH_ASKPASS_REQUIRE</c>.</summary>
    private static readonly Version AskPassRequireVersion = new(8, 4);

    /// <summary>Arguments for <c>ProcessStartInfo.ArgumentList</c>. Never contains a password.</summary>
    public static IReadOnlyList<string> Arguments(SshLaunchSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var host = HostForSsh(spec.Host);
        if (host.Length == 0) throw new ArgumentException("The host is empty.", nameof(spec));
        if (spec.Port is < 1 or > 65535) throw new ArgumentException("The port must be 1 to 65535.", nameof(spec));

        var args = new List<string> { "-p", spec.Port.ToString(CultureInfo.InvariantCulture) };
        if (!string.IsNullOrWhiteSpace(spec.UserName)) args.AddRange(["-l", spec.UserName.Trim()]);

        var options = spec.Options ?? SshOptions.Default;
        switch (options.Authentication)
        {
            case SshAuthentication.PrivateKey:
                if (!string.IsNullOrWhiteSpace(options.KeyFile)) args.AddRange(["-i", options.KeyFile.Trim(), "-o", "IdentitiesOnly=yes"]);
                break;
            case SshAuthentication.Password:
                args.AddRange(["-o", "PubkeyAuthentication=no", "-o", "PreferredAuthentications=keyboard-interactive,password"]);
                break;
        }

        if (spec.KnownHostsFiles.Count > 0)
        {
            var files = string.Join(' ', spec.KnownHostsFiles.Select(QuoteFile));
            args.AddRange(["-o", $"UserKnownHostsFile={files}"]);
        }

        args.AddRange(["-o", "StrictHostKeyChecking=yes", "--", host]);
        return args;
    }

    /// <summary>
    /// The version in the first line of <c>ssh -V</c> (<c>OpenSSH_for_Windows_8.1p1, LibreSSL 3.0.2</c> gives 8.1);
    /// <c>null</c> when there is none.
    /// </summary>
    public static Version? ParseVersion(string sshVersionOutput)
    {
        if (string.IsNullOrWhiteSpace(sshVersionOutput)) return null;
        var m = VersionPattern().Match(sshVersionOutput);
        return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            && int.TryParse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minor)
            ? new Version(major, minor)
            : null;
    }

    /// <summary>Whether ssh honours <c>SSH_ASKPASS_REQUIRE</c> (OpenSSH 8.4 and later). Unknown versions do not.</summary>
    public static bool SupportsAskPassRequire(Version? version) => version is not null && version >= AskPassRequireVersion;

    /// <summary>The host as ssh takes it: trimmed, without the brackets of an IPv6 literal.</summary>
    public static string HostForSsh(string host)
    {
        var h = host?.Trim() ?? "";
        return h.Length > 2 && h[0] == '[' && h[^1] == ']' ? h[1..^1].Trim() : h;
    }

    private static string QuoteFile(string file)
    {
        var f = file.Replace('\\', '/');
        return f.Contains(' ') ? $"\"{f}\"" : f;
    }

    [GeneratedRegex(@"_(\d+)\.(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
