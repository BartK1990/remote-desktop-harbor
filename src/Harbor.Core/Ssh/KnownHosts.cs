using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Harbor.Core.Ssh;

/// <summary>How a server's host key compares with the known hosts. SPEC FR-79</summary>
public enum HostKeyStatus
{
    /// <summary>No line names this host with this key type.</summary>
    Unknown,

    /// <summary>A line has this key.</summary>
    Known,

    /// <summary>A line has the same key type but another key.</summary>
    Changed,

    /// <summary>The key is listed with <c>@revoked</c>.</summary>
    Revoked,
}

/// <summary>
/// Result of <see cref="KnownHosts.Check"/>: <paramref name="ExistingFingerprints"/> are the keys of the same type that
/// are known for the host when <see cref="HostKeyStatus.Changed"/>; <paramref name="ChangedInOwnFile"/> says they all
/// come from the app's own file, which the app may rewrite (a user's file is never changed).
/// </summary>
public sealed record HostKeyCheck(HostKeyStatus Status, IReadOnlyList<string> ExistingFingerprints, bool ChangedInOwnFile);

/// <summary>
/// Reads and writes OpenSSH <c>known_hosts</c> files: plain, <c>[host]:port</c> and hashed (<c>|1|</c>) names,
/// wildcards, negation and <c>@revoked</c>; <c>@cert-authority</c> lines are ignored. OS-neutral and pure apart from
/// <see cref="Load"/>, <see cref="Append"/> and <see cref="Replace"/>. SPEC FR-79, ADR-0057
/// </summary>
public sealed class KnownHosts
{
    private sealed record KnownLine(string Source, string Patterns, string KeyType, byte[] Key, bool Revoked);

    private readonly List<KnownLine> lines;

    private KnownHosts(List<KnownLine> lines) => this.lines = lines;

    /// <summary>Reads <paramref name="text"/>; <paramref name="source"/> is the file it came from.</summary>
    public static KnownHosts Parse(string text, string? source = null)
    {
        var list = new List<KnownLine>();
        AddLines(list, text, source ?? "");
        return new KnownHosts(list);
    }

    /// <summary>Reads the files in order; missing or unreadable ones are skipped.</summary>
    public static KnownHosts Load(IEnumerable<string> files)
    {
        var list = new List<KnownLine>();
        foreach (var file in files)
        {
            try
            {
                AddLines(list, File.ReadAllText(file), file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // skipped
            }
        }

        return new KnownHosts(list);
    }

    private static void AddLines(List<KnownLine> list, string text, string source)
    {
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var fields = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            var i = 0;
            var revoked = false;
            if (fields[0][0] == '@')
            {
                if (fields[0] != "@revoked") continue; // @cert-authority and unknown markers are ignored
                revoked = true;
                i = 1;
            }

            if (fields.Length < i + 3) continue;
            byte[] key;
            try
            {
                key = Convert.FromBase64String(fields[i + 2]);
            }
            catch (FormatException)
            {
                continue;
            }

            list.Add(new KnownLine(source, fields[i], fields[i + 1], key, revoked));
        }
    }

    /// <summary>Compares a host's key with the known keys. <paramref name="ownFile"/> is the app's own file.</summary>
    public HostKeyCheck Check(string host, int port, string keyType, byte[] key, string? ownFile = null)
    {
        var matching = lines.Where(l => Matches(l.Patterns, host, port)).ToList();
        if (lines.Any(l => l.Revoked && l.Key.AsSpan().SequenceEqual(key)) ||
            matching.Any(l => l.Revoked && l.KeyType == keyType && l.Key.AsSpan().SequenceEqual(key)))
        {
            return new HostKeyCheck(HostKeyStatus.Revoked, [], false);
        }

        var sameType = matching.Where(l => !l.Revoked && l.KeyType == keyType).ToList();
        if (sameType.Any(l => l.Key.AsSpan().SequenceEqual(key))) return new HostKeyCheck(HostKeyStatus.Known, [], false);
        if (sameType.Count == 0) return new HostKeyCheck(HostKeyStatus.Unknown, [], false);

        var own = ownFile is null ? null : SafeFullPath(ownFile);
        var inOwn = own is not null && sameType.All(l => l.Source.Length > 0 &&
            string.Equals(SafeFullPath(l.Source), own, StringComparison.OrdinalIgnoreCase));
        return new HostKeyCheck(HostKeyStatus.Changed, sameType.Select(l => Fingerprint(l.Key)).Distinct().ToList(), inOwn);
    }

    /// <summary>The key types known for the host, in file order, without repeats.</summary>
    public IReadOnlyList<string> KeyTypesFor(string host, int port) =>
        lines.Where(l => !l.Revoked && Matches(l.Patterns, host, port)).Select(l => l.KeyType).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>The host as a known_hosts name: <c>host</c> for port 22, else <c>[host]:port</c> (lowercase).</summary>
    public static string HostPattern(string host, int port)
    {
        var h = SshCommandLine.HostForSsh(host).ToLowerInvariant();
        return port == 22 ? h : $"[{h}]:{port.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>The known_hosts line for a key: <c>&lt;name&gt; &lt;type&gt; &lt;base64&gt;</c>.</summary>
    public static string Line(string host, int port, string keyType, byte[] key) =>
        $"{HostPattern(host, port)} {keyType} {Convert.ToBase64String(key)}";

    /// <summary>The OpenSSH fingerprint: <c>SHA256:</c> and the unpadded base64 of the key's SHA-256.</summary>
    public static string Fingerprint(byte[] key) =>
        "SHA256:" + Convert.ToBase64String(SHA256.HashData(key)).TrimEnd('=');

    /// <summary>Appends the key to <paramref name="file"/>, creating the folder and file and starting on a new line.</summary>
    public static void Append(string file, string host, int port, string keyType, byte[] key)
    {
        var full = Path.GetFullPath(file);
        if (Path.GetDirectoryName(full) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        var prefix = "";
        if (File.Exists(full))
        {
            var existing = File.ReadAllText(full);
            if (existing.Length > 0 && !existing.EndsWith('\n')) prefix = Environment.NewLine;
        }

        File.AppendAllText(full, prefix + Line(host, port, keyType, key) + Environment.NewLine);
    }

    /// <summary>
    /// Removes the lines of <paramref name="file"/> that name this host (plain or hashed) with this key type, then
    /// appends the new key. Other lines are kept as they are.
    /// </summary>
    public static void Replace(string file, string host, int port, string keyType, byte[] key)
    {
        var full = Path.GetFullPath(file);
        if (File.Exists(full))
        {
            var kept = new List<string>();
            foreach (var raw in File.ReadAllText(full).Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                var fields = line.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length >= 3 && fields[0][0] != '#' && fields[0][0] != '@' && fields[1] == keyType && Matches(fields[0], host, port))
                {
                    continue;
                }

                kept.Add(line);
            }

            while (kept.Count > 0 && kept[^1].Length == 0) kept.RemoveAt(kept.Count - 1);
            File.WriteAllText(full, kept.Count == 0 ? "" : string.Join(Environment.NewLine, kept) + Environment.NewLine);
        }

        Append(full, host, port, keyType, key);
    }

    private static string SafeFullPath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }

    // A comma-separated pattern list matches when one non-negated pattern matches and no negated one does.
    private static bool Matches(string patterns, string host, int port)
    {
        var name = HostPattern(host, port);
        var matched = false;
        foreach (var pattern in patterns.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var negated = pattern[0] == '!';
            var p = negated ? pattern[1..] : pattern;
            if (!MatchesOne(p, name)) continue;
            if (negated) return false;
            matched = true;
        }

        return matched;
    }

    // HMAC-SHA1 is what the OpenSSH hashed known_hosts format uses; it only matches names, it protects nothing.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "Required by the OpenSSH hashed known_hosts format.")]
    private static bool MatchesOne(string pattern, string name)
    {
        if (pattern.StartsWith("|1|", StringComparison.Ordinal))
        {
            var parts = pattern.Split('|');
            if (parts.Length != 4) return false;
            try
            {
                var salt = Convert.FromBase64String(parts[2]);
                var hash = Convert.FromBase64String(parts[3]);
                return CryptographicOperations.FixedTimeEquals(HMACSHA1.HashData(salt, Encoding.UTF8.GetBytes(name)), hash);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        return Wildcard(pattern.ToLowerInvariant(), name);
    }

    // '*' = any run, '?' = one character.
    private static bool Wildcard(string pattern, string text)
    {
        int p = 0, t = 0, star = -1, mark = 0;
        while (t < text.Length)
        {
            if (p < pattern.Length && (pattern[p] == '?' || pattern[p] == text[t]) && pattern[p] != '*')
            {
                p++;
                t++;
            }
            else if (p < pattern.Length && pattern[p] == '*')
            {
                star = p++;
                mark = t;
            }
            else if (star >= 0)
            {
                p = star + 1;
                t = ++mark;
            }
            else
            {
                return false;
            }
        }

        while (p < pattern.Length && pattern[p] == '*') p++;
        return p == pattern.Length;
    }
}
