namespace Harbor.Ssh.Tests;

// SPEC FR-81: deleting or renaming a symbolic link must never touch the file it points to. SftpClient follows links
// (realpath), so RawSftp calls SSH.NET's SFTP session directly; this fails as soon as an SSH.NET update changes it.
public class RawSftpTests
{
    [Fact]
    public void The_SFTP_session_requests_that_do_not_follow_links_are_found() => Assert.True(RawSftp.IsSupported);
}
