using System.Security.Cryptography;
using System.Text;
using Harbor.Core.Ssh;

namespace Harbor.Core.Tests;

// SPEC FR-79: OpenSSH known_hosts reading and writing.
public class KnownHostsTests : IDisposable
{
    private static readonly byte[] KeyA = Encoding.ASCII.GetBytes("key-a");
    private static readonly byte[] KeyB = Encoding.ASCII.GetBytes("key-b");
    private readonly string folder = Path.Combine(Path.GetTempPath(), "harbor-kh-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private static string B64(byte[] key) => Convert.ToBase64String(key);

    [Fact]
    public void Fingerprint_is_openssh_style_unpadded_sha256()
    {
        // sha256("abc") in base64: ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0=
        Assert.Equal("SHA256:ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0", KnownHosts.Fingerprint(Encoding.ASCII.GetBytes("abc")));
    }

    [Fact]
    public void Host_patterns_and_lines()
    {
        Assert.Equal("srv.lan", KnownHosts.HostPattern("SRV.LAN", 22));
        Assert.Equal("[srv.lan]:2222", KnownHosts.HostPattern("Srv.Lan", 2222));
        Assert.Equal("[::1]:22022", KnownHosts.HostPattern("[::1]", 22022));
        Assert.Equal($"srv ssh-ed25519 {B64(KeyA)}", KnownHosts.Line("srv", 22, "ssh-ed25519", KeyA));
    }

    [Fact]
    public void Plain_line_is_known_for_port_22_only()
    {
        var kh = KnownHosts.Parse($"# comment\r\n\r\nSrv.Lan,10.0.0.1 ssh-ed25519 {B64(KeyA)} me@pc\r\n");
        Assert.Equal(HostKeyStatus.Known, kh.Check("srv.lan", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Known, kh.Check("10.0.0.1", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Unknown, kh.Check("srv.lan", 2222, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Unknown, kh.Check("other", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Unknown, kh.Check("srv.lan", 22, "ssh-rsa", KeyA).Status);
    }

    [Fact]
    public void Bracketed_port_form_matches_that_port()
    {
        var kh = KnownHosts.Parse($"[srv]:2222 ssh-ed25519 {B64(KeyA)}");
        Assert.Equal(HostKeyStatus.Known, kh.Check("srv", 2222, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Unknown, kh.Check("srv", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Unknown, kh.Check("srv", 2223, "ssh-ed25519", KeyA).Status);
    }

    [Fact]
    public void Hashed_names_are_matched()
    {
        var salt = RandomNumberGenerator.GetBytes(20);
#pragma warning disable CA5350 // OpenSSH hashed names are HMAC-SHA1
        string Hashed(string pattern) => $"|1|{Convert.ToBase64String(salt)}|{Convert.ToBase64String(HMACSHA1.HashData(salt, Encoding.UTF8.GetBytes(pattern)))}";
#pragma warning restore CA5350
        var kh = KnownHosts.Parse($"{Hashed("srv")} ssh-ed25519 {B64(KeyA)}\n{Hashed("[srv]:2222")} ssh-ed25519 {B64(KeyB)}\n");
        Assert.Equal(HostKeyStatus.Known, kh.Check("SRV", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Known, kh.Check("srv", 2222, "ssh-ed25519", KeyB).Status);
        Assert.Equal(HostKeyStatus.Unknown, kh.Check("srv2", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(["ssh-ed25519"], kh.KeyTypesFor("srv", 22));
    }

    [Fact]
    public void Wildcards_and_negation()
    {
        var kh = KnownHosts.Parse($"*.lan,!secret.lan,10.0.?.* ssh-ed25519 {B64(KeyA)}");
        Assert.Equal(HostKeyStatus.Known, kh.Check("web.lan", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Unknown, kh.Check("secret.lan", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Known, kh.Check("10.0.7.99", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Unknown, kh.Check("10.0.77.99", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Unknown, kh.Check("web.com", 22, "ssh-ed25519", KeyA).Status);
    }

    [Fact]
    public void Revoked_keys_are_never_trusted_and_cert_authority_is_ignored()
    {
        var kh = KnownHosts.Parse($"srv ssh-ed25519 {B64(KeyA)}\n@revoked * ssh-ed25519 {B64(KeyA)}\n@cert-authority * ssh-ed25519 {B64(KeyB)}\n");
        Assert.Equal(HostKeyStatus.Revoked, kh.Check("srv", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Revoked, kh.Check("elsewhere", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Unknown, kh.Check("other", 22, "ssh-ed25519", KeyB).Status);
    }

    [Fact]
    public void Another_key_of_the_same_type_is_a_change_and_other_types_are_not()
    {
        var path = Path.Combine(folder, "own");
        var kh = KnownHosts.Parse($"srv ssh-ed25519 {B64(KeyA)}\nsrv ssh-rsa {B64(KeyB)}\n", path);
        var changed = kh.Check("srv", 22, "ssh-ed25519", KeyB, path);
        Assert.Equal(HostKeyStatus.Changed, changed.Status);
        Assert.Equal([KnownHosts.Fingerprint(KeyA)], changed.ExistingFingerprints);
        Assert.True(changed.ChangedInOwnFile);
        Assert.Equal(["ssh-ed25519", "ssh-rsa"], kh.KeyTypesFor("srv", 22));
        Assert.Equal(HostKeyStatus.Unknown, kh.Check("srv", 22, "ecdsa-sha2-nistp256", KeyB, path).Status);
    }

    [Fact]
    public void Change_in_a_users_file_is_not_the_apps_to_rewrite()
    {
        Directory.CreateDirectory(folder);
        var own = Path.Combine(folder, "own");
        var user = Path.Combine(folder, "user");
        File.WriteAllText(user, $"srv ssh-ed25519 {B64(KeyA)}\n");
        File.WriteAllText(own, $"srv ssh-ed25519 {B64(KeyA)}\n");
        var kh = KnownHosts.Load([own, user, Path.Combine(folder, "missing")]);
        Assert.False(kh.Check("srv", 22, "ssh-ed25519", KeyB, own).ChangedInOwnFile);
        Assert.False(kh.Check("srv", 22, "ssh-ed25519", KeyB).ChangedInOwnFile);
        Assert.Equal(HostKeyStatus.Known, kh.Check("srv", 22, "ssh-ed25519", KeyA).Status);
    }

    [Fact]
    public void Append_creates_the_file_and_starts_on_a_new_line()
    {
        var file = Path.Combine(folder, "ssh", "known_hosts");
        KnownHosts.Append(file, "a", 22, "ssh-ed25519", KeyA);
        File.AppendAllText(file, "# no trailing newline");
        KnownHosts.Append(file, "b", 2222, "ssh-ed25519", KeyB);
        var lines = File.ReadAllLines(file);
        Assert.Equal([$"a ssh-ed25519 {B64(KeyA)}", "# no trailing newline", $"[b]:2222 ssh-ed25519 {B64(KeyB)}"], lines);
        Assert.Equal(HostKeyStatus.Known, KnownHosts.Load([file]).Check("b", 2222, "ssh-ed25519", KeyB).Status);
    }

    [Fact]
    public void Replace_removes_plain_and_hashed_lines_of_the_host_and_type_only()
    {
        var salt = RandomNumberGenerator.GetBytes(20);
#pragma warning disable CA5350
        var hashed = $"|1|{Convert.ToBase64String(salt)}|{Convert.ToBase64String(HMACSHA1.HashData(salt, Encoding.UTF8.GetBytes("srv")))}";
#pragma warning restore CA5350
        var file = Path.Combine(folder, "known_hosts");
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, $"# keep\nsrv,other ssh-ed25519 {B64(KeyA)}\n{hashed} ssh-ed25519 {B64(KeyA)}\nsrv ssh-rsa {B64(KeyA)}\nelse ssh-ed25519 {B64(KeyA)}\n");

        KnownHosts.Replace(file, "srv", 22, "ssh-ed25519", KeyB);

        var kh = KnownHosts.Load([file]);
        Assert.Equal(HostKeyStatus.Known, kh.Check("srv", 22, "ssh-ed25519", KeyB).Status);
        Assert.Equal(HostKeyStatus.Changed, kh.Check("srv", 22, "ssh-ed25519", KeyA).Status);
        Assert.Equal(HostKeyStatus.Known, kh.Check("srv", 22, "ssh-rsa", KeyA).Status);
        Assert.Equal(HostKeyStatus.Known, kh.Check("else", 22, "ssh-ed25519", KeyA).Status);
        Assert.Contains("# keep", File.ReadAllLines(file));
        Assert.Equal(1, File.ReadAllLines(file).Count(l => l.Contains(B64(KeyB), StringComparison.Ordinal)));
    }

    [Fact]
    public void Replace_creates_a_missing_file()
    {
        var file = Path.Combine(folder, "new", "known_hosts");
        KnownHosts.Replace(file, "srv", 22, "ssh-ed25519", KeyA);
        Assert.Equal([$"srv ssh-ed25519 {B64(KeyA)}"], File.ReadAllLines(file));
    }
}
