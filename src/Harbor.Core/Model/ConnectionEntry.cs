namespace Harbor.Core.Model;

/// <summary>
/// How an entry is stored. See SPEC FR-03.
/// </summary>
public enum EntryKind
{
    /// <summary>A full RDP profile: host plus .rdp settings, optionally with credentials.</summary>
    RdpConnection = 0,

    /// <summary>Only a credential (user + password, optional host). Launching uses default RDP settings.</summary>
    CredentialOnly = 1,

    /// <summary>
    /// Credentials (and optional host and port) of a system that is not reached with Remote Desktop — VNC, a web portal,
    /// a VPN… Never launched; the user copies what they need. SPEC FR-03, ADR-0033
    /// </summary>
    Other = 2,

    /// <summary>
    /// A host reached with SSH: opened in a terminal (Windows OpenSSH) and browsed with SFTP, never with Remote Desktop.
    /// SPEC FR-77, ADR-0057
    /// </summary>
    Ssh = 3,
}

/// <summary>
/// A stored remote desktop connection or credential. The password is never held in plain text
/// here: <see cref="PasswordCipher"/> is an encrypted envelope (see <c>SecretCipher</c>).
/// </summary>
public sealed record ConnectionEntry
{
    public const int DefaultRdpPort = 3389;

    /// <summary>Default port of an <see cref="EntryKind.Ssh"/> entry. SPEC FR-77</summary>
    public const int DefaultSshPort = 22;

    /// <summary>The port an entry of <paramref name="kind"/> uses unless told otherwise. SPEC FR-77</summary>
    public static int DefaultPortFor(EntryKind kind) => kind == EntryKind.Ssh ? DefaultSshPort : DefaultRdpPort;

    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public string? Folder { get; init; }
    public EntryKind Kind { get; init; } = EntryKind.RdpConnection;
    public string? Host { get; init; }
    public int Port { get; init; } = DefaultRdpPort;
    public string? Domain { get; init; }
    public string? UserName { get; init; }

    /// <summary>Extra .rdp file lines (<c>key:type:value</c>). Only meaningful for <see cref="EntryKind.RdpConnection"/>.</summary>
    public string? RdpSettings { get; init; }

    public string? Notes { get; init; }
    public byte[]? PasswordCipher { get; init; }

    /// <summary>Optimistic concurrency token, incremented by the store on every write. 0 = not yet stored.</summary>
    public long Version { get; init; }

    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; init; }
    public string? UpdatedBy { get; init; }
    public bool IsDeleted { get; init; }

    /// <summary>
    /// Shared-database mode only: the entry is kept in this PC's local vault and never written to the shared database.
    /// Set by <c>HarborWorkspace</c> from where the entry is stored; not a column. SPEC FR-29, ADR-0038
    /// </summary>
    public bool IsLocalOnly { get; init; }

    /// <summary>
    /// Accounts besides the default one (<see cref="UserName"/>, <see cref="Domain"/>, <see cref="PasswordCipher"/>),
    /// in display order. See SPEC FR-09, ADR-0019.
    /// </summary>
    public IReadOnlyList<ConnectionAccount> Accounts { get; init; } = [];

    public bool HasPassword => PasswordCipher is { Length: > 0 };

    /// <summary>
    /// Remote Desktop can open this entry: an RDP connection or credentials-only entry with a host (never
    /// <see cref="EntryKind.Other"/> or <see cref="EntryKind.Ssh"/>). SPEC FR-03
    /// </summary>
    public bool CanLaunch => Kind is EntryKind.RdpConnection or EntryKind.CredentialOnly && !string.IsNullOrWhiteSpace(Host);

    /// <summary>Connect is enabled: <see cref="CanLaunch"/> (Remote Desktop) or an SSH entry with a host. SPEC FR-03, FR-77</summary>
    public bool CanConnect => CanLaunch || (Kind == EntryKind.Ssh && !string.IsNullOrWhiteSpace(Host));

    /// <summary>
    /// Host as shown in the tree and details: <c>host</c>, or <c>host:port</c> when the port is not the default of the
    /// kind (<see cref="DefaultPortFor"/>); <c>null</c> without a host. SPEC FR-02, FR-77
    /// </summary>
    public string? Address => string.IsNullOrWhiteSpace(Host) ? null : Port == DefaultPortFor(Kind) ? Host : $"{Host}:{Port}";

    /// <summary>User name as Windows expects it: <c>DOMAIN\user</c> when a domain is set.</summary>
    public string? QualifiedUserName => Qualify(Domain, UserName);

    /// <summary>
    /// The user name <paramref name="account"/> connects as; an account without a domain uses the entry's.
    /// <c>null</c> selects the default account.
    /// </summary>
    public string? QualifiedUserNameFor(ConnectionAccount? account) =>
        account is null ? QualifiedUserName : Qualify(string.IsNullOrWhiteSpace(account.Domain) ? Domain : account.Domain, account.UserName);

    /// <summary>
    /// The user name an SSH connection signs in as: the user name of <paramref name="account"/> (<c>null</c> = the default
    /// account), trimmed, never with a domain; <c>null</c> when empty. SPEC FR-77
    /// </summary>
    public string? SshUserNameFor(ConnectionAccount? account) =>
        (account is null ? UserName : account.UserName) is { } user && user.Trim() is { Length: > 0 } trimmed ? trimmed : null;

    /// <summary>The additional account with <paramref name="accountId"/>, or <c>null</c> (the default account).</summary>
    public ConnectionAccount? FindAccount(Guid? accountId) =>
        accountId is { } id ? Accounts.FirstOrDefault(a => a.Id == id) : null;

    /// <summary>
    /// This entry as it connects with <paramref name="account"/>: that account's user and domain, no other accounts and
    /// no password cipher (the cipher is bound to the account, see <c>HarborWorkspace.RevealPassword</c>).
    /// <c>null</c> returns the entry itself.
    /// </summary>
    public ConnectionEntry ForAccount(ConnectionAccount? account) => account is null
        ? this
        : this with
        {
            Domain = string.IsNullOrWhiteSpace(account.Domain) ? Domain : account.Domain,
            UserName = account.UserName,
            PasswordCipher = null,
            Accounts = [],
        };

    private static string? Qualify(string? domain, string? userName) =>
        string.IsNullOrWhiteSpace(userName) ? null
        : string.IsNullOrWhiteSpace(domain) || userName.Contains('\\') || userName.Contains('@') ? userName
        : $"{domain}\\{userName}";

    /// <summary>
    /// The name of a duplicate of an entry named <paramref name="name"/> (SPEC FR-73): <c>Web 01 (copy)</c>, then
    /// <c>Web 01 (copy 2)</c>… — the first one not in <paramref name="taken"/> (ignoring case). Duplicating a copy counts on
    /// from its base name instead of adding another "(copy)".
    /// </summary>
    public static string CopyName(string name, IEnumerable<string> taken)
    {
        var used = new HashSet<string>(taken.Select(t => t.Trim()), StringComparer.CurrentCultureIgnoreCase);
        var match = System.Text.RegularExpressions.Regex.Match(name.Trim(), @"^(?<base>.*?)\s*\(copy(?:\s+\d+)?\)$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        var baseName = match.Success && match.Groups["base"].Length > 0 ? match.Groups["base"].Value : name.Trim();
        for (var n = 1; ; n++)
        {
            var candidate = n == 1 ? $"{baseName} (copy)" : $"{baseName} (copy {n})";
            if (!used.Contains(candidate)) return candidate;
        }
    }

    public static ConnectionEntry CreateNew(string name, EntryKind kind = EntryKind.RdpConnection) =>
        new() { Id = Guid.NewGuid(), Name = name, Kind = kind };
}
