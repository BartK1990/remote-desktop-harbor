using Harbor.Core.Ssh;
using Xunit;

namespace Harbor.Core.Tests;

public sealed class SshLaunchRequestTests
{
    // SPEC FR-78, NFR-12: a launch request never prints its secret.
    [Fact]
    public void ToString_does_not_contain_the_secret()
    {
        var spec = new SshLaunchSpec("host", 22, "user", SshOptions.Default, []);
        var request = new SshLaunchRequest(spec, "s3cret-Passw0rd", _ => Task.FromResult<string?>(null));

        Assert.DoesNotContain("s3cret-Passw0rd", request.ToString());
        Assert.Contains("host", request.ToString());
    }
}
