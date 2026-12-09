using Harbor.Core.Ssh;

namespace Harbor.Core.Tests;

// SPEC FR-77: SSH options live as "ssh …" lines in the entry's settings text.
public class SshOptionsTests
{
    [Fact]
    public void Default_writes_no_lines()
    {
        Assert.Null(SshOptions.Default.WriteTo(null));
        Assert.Equal("a:i:1", SshOptions.Default.WriteTo("a:i:1"));
    }

    [Fact]
    public void Parse_reads_each_authentication_case_insensitively()
    {
        Assert.Equal(SshAuthentication.Password, SshOptions.Parse(null).Authentication);
        Assert.Equal(SshAuthentication.Agent, SshOptions.Parse("SSH Auth:s:AGENT").Authentication);
        var key = SshOptions.Parse("x:i:1\r\nssh auth:s:key\r\nssh key file:s:C:\\keys\\id_ed25519\r\n");
        Assert.Equal(new SshOptions(SshAuthentication.PrivateKey, "C:\\keys\\id_ed25519"), key);
        Assert.Equal(SshAuthentication.Password, SshOptions.Parse("ssh auth:s:bogus").Authentication);
    }

    [Fact]
    public void WriteTo_replaces_ssh_lines_and_keeps_the_others()
    {
        var written = new SshOptions(SshAuthentication.PrivateKey, "/home/me/id").WriteTo("screen mode id:i:2\nssh auth:s:agent\nssh key file:s:old\nfoo:s:bar");
        Assert.Equal("screen mode id:i:2\r\nfoo:s:bar\r\nssh auth:s:key\r\nssh key file:s:/home/me/id", written);
        Assert.Equal(new SshOptions(SshAuthentication.PrivateKey, "/home/me/id"), SshOptions.Parse(written));
    }

    [Fact]
    public void Key_file_is_only_written_for_private_key_authentication()
    {
        Assert.Equal("ssh auth:s:agent", new SshOptions(SshAuthentication.Agent, "k").WriteTo(null));
        Assert.Null(new SshOptions(SshAuthentication.Password, "k").WriteTo("ssh key file:s:k\r\nssh auth:s:key"));
    }
}
