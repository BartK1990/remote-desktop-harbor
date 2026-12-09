using System.Text;
using Harbor.Core.Ssh;

namespace Harbor.Core.Tests;

// SPEC FR-83, ADR-0060: the hand-off protocol to Harbor's terminal process.
public class SshTerminalLaunchTests
{
    private static readonly SshTerminalLaunch Launch = new("srv.example", 2222, "root", SshAuthentication.PrivateKey,
        @"C:\keys\id_ed25519", "s3cret-päss", "Web — root@srv.example", [@"C:\a\known_hosts", @"C:\b\known_hosts"]);

    [Fact]
    public void ToString_hides_the_secret()
    {
        Assert.DoesNotContain("s3cret", Launch.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("s3cret", new SshTerminalResponse(true, Launch).ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Request_and_response_round_trip_one_line_each()
    {
        var stream = new MemoryStream();
        await SshTerminalProtocol.WriteRequestAsync(stream, new SshTerminalRequest("tok"), default);
        await SshTerminalProtocol.WriteResponseAsync(stream, new SshTerminalResponse(true, Launch), default);
        Assert.Equal(2, Encoding.UTF8.GetString(stream.ToArray()).Count(c => c == '\n'));

        stream.Position = 0;
        Assert.Equal(new SshTerminalRequest("tok"), await SshTerminalProtocol.ReadRequestAsync(stream, default));
        var response = await SshTerminalProtocol.ReadResponseAsync(stream, default);
        Assert.True(response!.Ok);
        var read = response.Launch!;
        Assert.Equal((Launch.Host, Launch.Port, Launch.UserName, Launch.Authentication, Launch.KeyFile, Launch.Secret, Launch.Title),
            (read.Host, read.Port, read.UserName, read.Authentication, read.KeyFile, read.Secret, read.Title));
        Assert.Equal(Launch.KnownHostsFiles, read.KnownHostsFiles);
    }

    [Fact]
    public async Task A_refusal_round_trips_without_a_launch()
    {
        var stream = new MemoryStream();
        await SshTerminalProtocol.WriteResponseAsync(stream, new SshTerminalResponse(false, null), default);
        stream.Position = 0;
        Assert.Equal(new SshTerminalResponse(false, null), await SshTerminalProtocol.ReadResponseAsync(stream, default));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json\n")]
    [InlineData("no newline at all")]
    public async Task Malformed_input_reads_as_null(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        Assert.Null(await SshTerminalProtocol.ReadRequestAsync(stream, default));
        stream.Position = 0;
        Assert.Null(await SshTerminalProtocol.ReadResponseAsync(stream, default));
    }

    [Theory]
    [InlineData("{\"token\":null}\n")]
    [InlineData("{}\n")]
    public async Task A_request_without_a_token_reads_as_null(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        Assert.Null(await SshTerminalProtocol.ReadRequestAsync(stream, default));
    }

    [Fact]
    public async Task A_launch_response_without_a_launch_is_not_ok_or_malformed()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("{\"ok\":true,\"launch\":{\"port\":1}}\n"));
        Assert.Null(await SshTerminalProtocol.ReadResponseAsync(stream, default));
    }

    [Fact]
    public async Task A_message_over_the_size_limit_reads_as_null()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(new string('x', SshAskPass.MaxMessageBytes + 10) + "\n"));
        Assert.Null(await SshTerminalProtocol.ReadRequestAsync(stream, default));
    }

    [Fact]
    public void Variable_names_and_pipe_names()
    {
        Assert.Equal("HARBOR_TERMINAL_PIPE", SshTerminalProtocol.PipeVariable);
        Assert.Equal("HARBOR_TERMINAL_TOKEN", SshTerminalProtocol.TokenVariable);
        Assert.Matches("^harbor-terminal-[0-9a-f]{32}$", SshTerminalProtocol.NewPipeName());
    }
}
