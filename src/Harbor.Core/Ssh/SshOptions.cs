namespace Harbor.Core.Ssh;

/// <summary>How an SSH connection authenticates. SPEC FR-77</summary>
public enum SshAuthentication
{
    /// <summary>The entry's password.</summary>
    Password = 0,

    /// <summary>A private key file on this PC; the entry's password, if any, is its passphrase.</summary>
    PrivateKey = 1,

    /// <summary>The user's SSH agent and default keys; the password is not used.</summary>
    Agent = 2,
}

/// <summary>
/// SSH options of an entry, kept as <c>ssh …</c> lines in the entry's settings text (the <c>RdpSettings</c> column), so
/// older versions keep them: <c>ssh auth:s:password|key|agent</c> and <c>ssh key file:s:&lt;path&gt;</c>.
/// Private keys themselves are never stored. SPEC FR-77, ADR-0057
/// </summary>
public sealed record SshOptions(SshAuthentication Authentication = SshAuthentication.Password, string? KeyFile = null)
{
    private const string AuthKey = "ssh auth";
    private const string KeyFileKey = "ssh key file";

    /// <summary>Password authentication, no key file; writes no lines.</summary>
    public static SshOptions Default { get; } = new();

    /// <summary>Reads the options from <paramref name="settings"/>; other lines are ignored, unknown values mean password.</summary>
    public static SshOptions Parse(string? settings)
    {
        var auth = SshAuthentication.Password;
        string? keyFile = null;
        foreach (var line in Lines(settings))
        {
            if (!TrySplit(line, out var key, out var value)) continue;
            if (key.Equals(AuthKey, StringComparison.OrdinalIgnoreCase))
            {
                auth = value.Trim().ToLowerInvariant() switch
                {
                    "key" => SshAuthentication.PrivateKey,
                    "agent" => SshAuthentication.Agent,
                    _ => SshAuthentication.Password,
                };
            }
            else if (key.Equals(KeyFileKey, StringComparison.OrdinalIgnoreCase))
            {
                keyFile = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            }
        }

        return new SshOptions(auth, keyFile);
    }

    /// <summary>
    /// <paramref name="settings"/> with the ssh lines replaced by these options; every other line is kept as it is.
    /// <c>null</c> when nothing remains.
    /// </summary>
    public string? WriteTo(string? settings)
    {
        var lines = Lines(settings).Where(l => !(TrySplit(l, out var key, out _) &&
            (key.Equals(AuthKey, StringComparison.OrdinalIgnoreCase) || key.Equals(KeyFileKey, StringComparison.OrdinalIgnoreCase)))).ToList();
        switch (Authentication)
        {
            case SshAuthentication.PrivateKey:
                lines.Add($"{AuthKey}:s:key");
                if (!string.IsNullOrWhiteSpace(KeyFile)) lines.Add($"{KeyFileKey}:s:{KeyFile.Trim()}");
                break;
            case SshAuthentication.Agent:
                lines.Add($"{AuthKey}:s:agent");
                break;
        }

        return lines.Count == 0 ? null : string.Join("\r\n", lines);
    }

    private static IEnumerable<string> Lines(string? text) =>
        string.IsNullOrEmpty(text)
            ? []
            : text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0);

    // "key:type:value" — the value may itself contain colons (C:\keys\id_ed25519).
    private static bool TrySplit(string line, out string key, out string value)
    {
        key = value = "";
        var first = line.IndexOf(':');
        if (first < 0) return false;
        var second = line.IndexOf(':', first + 1);
        if (second < 0) return false;
        key = line[..first].Trim();
        value = line[(second + 1)..];
        return true;
    }
}
