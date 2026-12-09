using Harbor.Core.Ssh;

namespace Harbor.Core.Tests;

// SPEC FR-78: ssh.exe arguments never hold a password.
public class SshCommandLineTests
{
    private static SshLaunchSpec Spec(SshOptions? options = null, string host = "srv", int port = 22, string? user = "root", params string[] known) =>
        new(host, port, user, options ?? SshOptions.Default, known);

    [Fact]
    public void Password_authentication_arguments()
    {
        Assert.Equal(
            ["-p", "22", "-l", "root", "-o", "PubkeyAuthentication=no", "-o", "PreferredAuthentications=keyboard-interactive,password",
                "-o", "StrictHostKeyChecking=yes", "--", "srv"],
            SshCommandLine.Arguments(Spec()));
    }

    [Fact]
    public void Private_key_arguments_and_no_user()
    {
        var args = SshCommandLine.Arguments(Spec(new SshOptions(SshAuthentication.PrivateKey, "C:\\k\\id"), port: 2222, user: null));
        Assert.Equal(["-p", "2222", "-i", "C:\\k\\id", "-o", "IdentitiesOnly=yes", "-o", "StrictHostKeyChecking=yes", "--", "srv"], args);
    }

    [Fact]
    public void Agent_adds_no_authentication_options()
    {
        Assert.Equal(["-p", "22", "-l", "root", "-o", "StrictHostKeyChecking=yes", "--", "srv"],
            SshCommandLine.Arguments(Spec(new SshOptions(SshAuthentication.Agent))));
    }

    [Fact]
    public void Known_hosts_files_use_forward_slashes_and_quote_spaces()
    {
        var args = SshCommandLine.Arguments(Spec(new SshOptions(SshAuthentication.Agent), known: ["C:\\Users\\Jo Doe\\known_hosts", "C:\\Users\\jo\\.ssh\\known_hosts"]));
        Assert.Contains("UserKnownHostsFile=\"C:/Users/Jo Doe/known_hosts\" C:/Users/jo/.ssh/known_hosts", args);
        Assert.True(args.ToList().IndexOf("UserKnownHostsFile=\"C:/Users/Jo Doe/known_hosts\" C:/Users/jo/.ssh/known_hosts")
            < args.ToList().IndexOf("StrictHostKeyChecking=yes"));
    }

    [Fact]
    public void Ipv6_brackets_are_removed_and_the_host_follows_the_separator()
    {
        Assert.Equal("fe80::1", SshCommandLine.HostForSsh(" [fe80::1] "));
        Assert.Equal("srv", SshCommandLine.HostForSsh(" srv "));
        var args = SshCommandLine.Arguments(Spec(host: "[::1]"));
        Assert.Equal("::1", args[^1]);
        Assert.Equal("--", args[^2]);
    }

    [Theory]
    [InlineData("", 22)]
    [InlineData("srv", 0)]
    [InlineData("srv", 65536)]
    public void Invalid_host_or_port_throws(string host, int port) =>
        Assert.Throws<ArgumentException>(() => SshCommandLine.Arguments(Spec(host: host, port: port)));

    [Fact]
    public void The_password_can_not_get_in()
    {
        Assert.DoesNotContain(SshCommandLine.Arguments(Spec()), a => a.Contains("password", StringComparison.OrdinalIgnoreCase) && !a.StartsWith("PreferredAuthentications", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("OpenSSH_for_Windows_8.1p1, LibreSSL 3.0.2", 8, 1)]
    [InlineData("OpenSSH_9.5p1 Ubuntu-1, OpenSSL 3.0", 9, 5)]
    [InlineData("OpenSSH_for_Windows_9.5p2 Win32-OpenSSH-GUI, LibreSSL 3.8.2\r\n", 9, 5)]
    public void Version_is_parsed(string output, int major, int minor) =>
        Assert.Equal(new Version(major, minor), SshCommandLine.ParseVersion(output));

    [Theory]
    [InlineData("")]
    [InlineData("not ssh")]
    public void Unparsable_version_is_null(string output) => Assert.Null(SshCommandLine.ParseVersion(output));

    [Fact]
    public void Askpass_require_needs_openssh_8_4()
    {
        Assert.False(SshCommandLine.SupportsAskPassRequire(null));
        Assert.False(SshCommandLine.SupportsAskPassRequire(new Version(8, 1)));
        Assert.False(SshCommandLine.SupportsAskPassRequire(new Version(8, 3)));
        Assert.True(SshCommandLine.SupportsAskPassRequire(new Version(8, 4)));
        Assert.True(SshCommandLine.SupportsAskPassRequire(new Version(9, 5)));
    }
}
