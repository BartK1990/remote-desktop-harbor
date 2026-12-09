using System.Security.Cryptography;
using Harbor.Core.Ssh;
using Harbor.Ssh;
using Renci.SshNet;

namespace Harbor.Ssh.Tests;

public sealed class SshConnectionFactoryTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "harbor-ssh-" + Guid.NewGuid().ToString("N"));

    public SshConnectionFactoryTests() => Directory.CreateDirectory(Path.Combine(dir, ".ssh"));

    public void Dispose() => Directory.Delete(dir, true);

    private static string NewRsaPem() => RSA.Create(2048).ExportRSAPrivateKeyPem();

    private SshTarget Target(SshOptions options, string? secret = null) => new("host", 22, "bob", options, secret, dir);

    [Fact]
    public void Password_builds_password_and_keyboard_interactive()
    {
        var methods = SshConnectionFactory.CreateMethods(Target(SshOptions.Default, "pw"));
        Assert.Collection(methods, m => Assert.IsType<PasswordAuthenticationMethod>(m), m => Assert.IsType<KeyboardInteractiveAuthenticationMethod>(m));
    }

    [Fact]
    public void Create_uses_timeout_and_bare_ipv6_host()
    {
        var info = SshConnectionFactory.Create(new SshTarget("[::1]", 2222, "bob", SshOptions.Default, null));
        Assert.Equal("::1", info.Host);
        Assert.Equal(2222, info.Port);
        Assert.Equal(TimeSpan.FromSeconds(15), info.Timeout);
    }

    [Fact]
    public void PrivateKey_loads_the_file()
    {
        var key = Path.Combine(dir, "mykey");
        File.WriteAllText(key, NewRsaPem());
        var methods = SshConnectionFactory.CreateMethods(Target(new SshOptions(SshAuthentication.PrivateKey, key)));
        Assert.IsType<PrivateKeyAuthenticationMethod>(Assert.Single(methods));
    }

    [Fact]
    public void PrivateKey_missing_file_names_the_path()
    {
        var key = Path.Combine(dir, "nope");
        var ex = Assert.Throws<FileNotFoundException>(() => SshConnectionFactory.CreateMethods(Target(new SshOptions(SshAuthentication.PrivateKey, key))));
        Assert.Contains(key, ex.Message);
    }

    [Fact]
    public void PrivateKey_garbage_is_a_sign_in_error()
    {
        var key = Path.Combine(dir, "bad");
        File.WriteAllText(key, "this is not a key");
        Assert.Throws<SshSignInException>(() => SshConnectionFactory.CreateMethods(Target(new SshOptions(SshAuthentication.PrivateKey, key))));
    }

    [Fact]
    public void Agent_uses_default_key_files()
    {
        File.WriteAllText(Path.Combine(dir, ".ssh", "id_rsa"), NewRsaPem());
        var methods = SshConnectionFactory.CreateMethods(Target(new SshOptions(SshAuthentication.Agent)));
        Assert.IsType<PrivateKeyAuthenticationMethod>(Assert.Single(methods));
    }

    [Fact]
    public void Agent_without_keys_explains()
    {
        var ex = Assert.Throws<SshSignInException>(() => SshConnectionFactory.CreateMethods(Target(new SshOptions(SshAuthentication.Agent))));
        Assert.Contains("No usable key", ex.Message);
        Assert.Contains(".ssh", ex.Message);
    }

    [Fact]
    public void Agent_skips_unloadable_keys()
    {
        File.WriteAllText(Path.Combine(dir, ".ssh", "id_ed25519"), "garbage");
        var ex = Assert.Throws<SshSignInException>(() => SshConnectionFactory.CreateMethods(Target(new SshOptions(SshAuthentication.Agent))));
        Assert.Contains("No usable key", ex.Message);

        File.WriteAllText(Path.Combine(dir, ".ssh", "id_rsa"), NewRsaPem());
        var methods = SshConnectionFactory.CreateMethods(Target(new SshOptions(SshAuthentication.Agent)));
        Assert.Single(methods);
    }

    [Fact]
    public void Target_ToString_hides_the_secret()
    {
        var text = new SshTarget("h", 22, "bob", SshOptions.Default, "s3cret-value").ToString();
        Assert.DoesNotContain("s3cret-value", text);
        Assert.Contains("bob@h:22", text);
    }
}
