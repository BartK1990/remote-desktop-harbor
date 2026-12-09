using Harbor.Core.Ssh;

namespace Harbor.Core.Tests;

// SPEC FR-81, FR-82: POSIX paths for SFTP.
public class RemotePathTests
{
    [Theory]
    [InlineData("/", "a", "/a")]
    [InlineData("/home/me", "f.txt", "/home/me/f.txt")]
    [InlineData("/home/me/", "f.txt", "/home/me/f.txt")]
    [InlineData("", "f", "f")]
    [InlineData("rel", "f", "rel/f")]
    public void Combine(string folder, string name, string expected) => Assert.Equal(expected, RemotePath.Combine(folder, name));

    [Theory]
    [InlineData("/", "/")]
    [InlineData("/a", "/")]
    [InlineData("/a/b", "/a")]
    [InlineData("/a/b/", "/a")]
    [InlineData("a/b", "a")]
    public void Parent(string path, string expected) => Assert.Equal(expected, RemotePath.Parent(path));

    [Theory]
    [InlineData("/", "")]
    [InlineData("/a", "a")]
    [InlineData("/a/b.txt", "b.txt")]
    [InlineData("/a/b/", "b")]
    [InlineData("x", "x")]
    public void Name(string path, string expected) => Assert.Equal(expected, RemotePath.Name(path));

    [Theory]
    [InlineData("/a//b///c", "/a/b/c")]
    [InlineData("/a/./b", "/a/b")]
    [InlineData("/a/b/../c", "/a/c")]
    [InlineData("/../..", "/")]
    [InlineData("/a/../../b", "/b")]
    [InlineData("a/b/", "a/b")]
    [InlineData("a/../b", "b")]
    [InlineData("../a", "../a")]
    [InlineData("//", "/")]
    [InlineData("/", "/")]
    [InlineData("/a/", "/a")]
    public void Normalize(string path, string expected) => Assert.Equal(expected, RemotePath.Normalize(path));

    [Fact]
    public void IsRoot_and_partial_path()
    {
        Assert.True(RemotePath.IsRoot("/"));
        Assert.False(RemotePath.IsRoot("/a"));
        Assert.False(RemotePath.IsRoot(""));
        Assert.Equal("/a/b.txt.harbor-part", RemotePath.PartialPath("/a/b.txt"));
    }

    [Theory]
    [InlineData("report.txt", "report.txt")]
    [InlineData("a:b*c?.txt", "a_b_c_.txt")]
    [InlineData("a<b>c\"d|e\\f/g", "a_b_c_d_e_f_g")]
    [InlineData("name. . ", "name")]
    [InlineData("tab\there", "tab_here")]
    [InlineData("...", "_")]
    public void LocalNameFor(string remote, string expected) => Assert.Equal(expected, RemotePath.LocalNameFor(remote));
}
