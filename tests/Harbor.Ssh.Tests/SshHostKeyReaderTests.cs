using System.Net;
using System.Net.Sockets;
using Harbor.Core.Ssh;
using Harbor.Ssh;

namespace Harbor.Ssh.Tests;

public sealed class SshHostKeyReaderTests
{
    [Fact]
    public void Preferred_types_come_first_and_others_keep_their_order()
    {
        var d = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2, ["c"] = 3, ["d"] = 4 };
        SshHostKeyReader.PreferHostKeyTypes(d, ["c", "missing", "b"]);
        Assert.Equal(["c", "b", "a", "d"], d.Keys);
        Assert.Equal(3, d["c"]);
    }

    [Fact]
    public void No_preference_changes_nothing()
    {
        var d = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };
        SshHostKeyReader.PreferHostKeyTypes(d, []);
        Assert.Equal(["a", "b"], d.Keys);
    }

    [Fact]
    public async Task Closed_port_throws_IOException_quickly()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var task = SshHostKeyReader.ReadAsync("127.0.0.1", port, [], CancellationToken.None);
        var ex = await Assert.ThrowsAsync<IOException>(() => task);
        Assert.Contains("127.0.0.1", ex.Message);
    }

    [Fact]
    public void Fingerprint_and_policy()
    {
        var key = new byte[] { 1, 2, 3 };
        var hk = new ServerHostKey("ssh-ed25519", key);
        Assert.Equal(KnownHosts.Fingerprint(key), hk.Fingerprint);
        var known = KnownHosts.Parse(KnownHosts.Line("h", 22, "ssh-ed25519", key));
        Assert.Equal(HostKeyStatus.Known, HostKeyPolicy.Evaluate(known, "h", 22, hk, "own").Status);
        Assert.Equal(HostKeyStatus.Unknown, HostKeyPolicy.Evaluate(KnownHosts.Parse(""), "h", 22, hk, "own").Status);
    }
}
