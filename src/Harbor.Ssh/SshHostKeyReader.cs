using System.Net.Sockets;
using Harbor.Core.Ssh;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace Harbor.Ssh;

/// <summary>A host key as the server sent it. SPEC FR-79</summary>
public sealed record ServerHostKey(string KeyType, byte[] Key)
{
    /// <summary>The OpenSSH <c>SHA256:</c> fingerprint.</summary>
    public string Fingerprint => KnownHosts.Fingerprint(Key);
}

/// <summary>Compares a server's key with the known hosts. SPEC FR-79, ADR-0057</summary>
public static class HostKeyPolicy
{
    /// <summary>Thin wrapper over <see cref="KnownHosts.Check"/>; <paramref name="ownFile"/> is the app's own known_hosts file.</summary>
    public static HostKeyCheck Evaluate(KnownHosts known, string host, int port, ServerHostKey key, string ownFile) =>
        known.Check(host, port, key.KeyType, key.Key, ownFile);
}

/// <summary>
/// Reads a server's host key without signing in: the handshake is run with the <c>none</c> method, so no credential is
/// sent, and stopped after the key arrived. SPEC FR-79, ADR-0057
/// </summary>
public static class SshHostKeyReader
{
    /// <summary>
    /// Reads the host key. <paramref name="preferredKeyTypes"/> (the key types already known for the host) are offered
    /// first so the key matches what ssh.exe will verify. Failures surface as <see cref="IOException"/>.
    /// </summary>
    public static Task<ServerHostKey> ReadAsync(string host, int port, IReadOnlyList<string> preferredKeyTypes, CancellationToken ct) =>
        Task.Run(() => Read(host, port, preferredKeyTypes, ct), ct);

    private static ServerHostKey Read(string host, int port, IReadOnlyList<string> preferredKeyTypes, CancellationToken ct)
    {
        var name = SshCommandLine.HostForSsh(host);
        var info = new ConnectionInfo(name, port, "harbor", new NoneAuthenticationMethod("harbor")) { Timeout = SshConnectionFactory.ConnectTimeout };
        PreferHostKeyTypes(info.HostKeyAlgorithms, preferredKeyTypes);

        ServerHostKey? received = null;
        using var client = new SshClient(info);
        client.HostKeyReceived += (_, e) =>
        {
            received = new ServerHostKey(e.HostKeyName, e.HostKey);
            e.CanTrust = true;
        };
        try
        {
            ct.ThrowIfCancellationRequested();
            using var registration = ct.Register(() =>
            {
                try { client.Disconnect(); } catch (Exception) { /* already gone */ }
            });
            client.Connect();
        }
        catch (SshAuthenticationException) when (received is not null)
        {
            // Expected: the server refuses "none"; the key was read before that.
        }
        catch (Exception ex) when (received is null && ex is SshException or SocketException or IOException or TimeoutException or InvalidOperationException)
        {
            ct.ThrowIfCancellationRequested();
            throw new IOException($"Cannot reach {name}:{port}: {ex.Message}", ex);
        }

        ct.ThrowIfCancellationRequested();
        return received ?? throw new IOException($"{name}:{port} did not send a host key.");
    }

    /// <summary>Moves the algorithms named in <paramref name="preferred"/> to the front (in that order), keeping the others behind them.</summary>
    internal static void PreferHostKeyTypes<TValue>(IDictionary<string, TValue> algorithms, IReadOnlyList<string> preferred)
    {
        if (preferred.Count == 0) return;
        var all = algorithms.ToList();
        var ordered = preferred.Where(algorithms.ContainsKey).Distinct(StringComparer.Ordinal)
            .Select(p => all.First(kv => kv.Key == p))
            .Concat(all.Where(kv => !preferred.Contains(kv.Key, StringComparer.Ordinal)))
            .ToList();
        algorithms.Clear();
        foreach (var kv in ordered) algorithms.Add(kv.Key, kv.Value);
    }
}
