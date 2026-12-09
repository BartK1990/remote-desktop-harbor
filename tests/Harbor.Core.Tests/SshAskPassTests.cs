using System.Text;
using Harbor.Core.Ssh;

namespace Harbor.Core.Tests;

// SPEC FR-79: the askpass hand-off protocol and answering rules.
public class SshAskPassTests
{
    [Fact]
    public void Tokens_and_pipe_names_are_random_hex()
    {
        var token = SshAskPass.NewToken();
        Assert.Equal(64, token.Length);
        Assert.Matches("^[0-9a-f]+$", token);
        Assert.NotEqual(token, SshAskPass.NewToken());
        var pipe = SshAskPass.NewPipeName();
        Assert.Matches("^harbor-askpass-[0-9a-f]{32}$", pipe);
    }

    [Theory]
    [InlineData("root@srv's password: ", AskPassPromptKind.Password)]
    [InlineData("Enter passphrase for key '/home/me/id': ", AskPassPromptKind.Passphrase)]
    [InlineData("Are you sure you want to continue connecting (yes/no/[fingerprint])? ", AskPassPromptKind.HostKey)]
    [InlineData("The ECDSA key fingerprint is SHA256:abc. password", AskPassPromptKind.HostKey)]
    [InlineData("Verification code: ", AskPassPromptKind.Other)]
    [InlineData("PASSWORD:", AskPassPromptKind.Password)]
    public void Prompts_are_classified(string prompt, AskPassPromptKind kind) => Assert.Equal(kind, SshAskPass.Classify(prompt));

    [Fact]
    public async Task Request_and_response_round_trip_one_line_each()
    {
        var stream = new MemoryStream();
        await SshAskPass.WriteRequestAsync(stream, new AskPassRequest("tok", "Password: "), default);
        await SshAskPass.WriteResponseAsync(stream, new AskPassResponse(true, "päss"), default);
        Assert.Equal(2, Encoding.UTF8.GetString(stream.ToArray()).Count(c => c == '\n'));
        Assert.Contains("\"token\":\"tok\"", Encoding.UTF8.GetString(stream.ToArray()), StringComparison.Ordinal);

        stream.Position = 0;
        Assert.Equal(new AskPassRequest("tok", "Password: "), await SshAskPass.ReadRequestAsync(stream, default));
        Assert.Equal(new AskPassResponse(true, "päss"), await SshAskPass.ReadResponseAsync(stream, default));
        Assert.Null(await SshAskPass.ReadResponseAsync(stream, default));
    }

    [Fact]
    public async Task Malformed_or_oversized_messages_read_as_null()
    {
        Assert.Null(await SshAskPass.ReadRequestAsync(new MemoryStream("not json\n"u8.ToArray()), default));
        Assert.Null(await SshAskPass.ReadRequestAsync(new MemoryStream("{\"token\":\"a\"}\n"u8.ToArray()), default));
        Assert.Null(await SshAskPass.ReadRequestAsync(new MemoryStream("{\"token\":\"a\",\"prompt\":\"b\"}"u8.ToArray()), default)); // no newline
        var big = new MemoryStream(new byte[SshAskPass.MaxMessageBytes + 10].Select(_ => (byte)'a').Append((byte)'\n').ToArray());
        Assert.Null(await SshAskPass.ReadRequestAsync(big, default));
    }

    [Fact]
    public void Response_does_not_print_the_answer() =>
        Assert.DoesNotContain("hunter2", new AskPassResponse(true, "hunter2").ToString(), StringComparison.Ordinal);

    private static AskPassSession Session(string? secret, List<string> asked, string? userAnswer = "typed") =>
        new("tok", secret, p =>
        {
            asked.Add(p);
            return Task.FromResult(userAnswer);
        });

    [Fact]
    public async Task Secret_answers_the_first_password_prompt_only_then_the_user_is_asked()
    {
        var asked = new List<string>();
        var session = Session("s3cret", asked);
        Assert.Equal("s3cret", await session.AnswerAsync(new AskPassRequest("tok", "x's password: ")));
        Assert.Empty(asked);
        Assert.Equal("typed", await session.AnswerAsync(new AskPassRequest("tok", "x's password: ")));
        Assert.Single(asked);
    }

    [Fact]
    public async Task Passphrase_prompt_uses_the_secret_and_other_prompts_ask_the_user()
    {
        var asked = new List<string>();
        var session = Session("pp", asked);
        Assert.Equal("typed", await session.AnswerAsync(new AskPassRequest("tok", "Verification code: ")));
        Assert.Equal("pp", await session.AnswerAsync(new AskPassRequest("tok", "Enter passphrase for key 'k': ")));
        Assert.Equal(["Verification code: "], asked);
    }

    [Fact]
    public async Task Without_a_secret_the_user_is_asked()
    {
        var asked = new List<string>();
        Assert.Equal("typed", await Session(null, asked).AnswerAsync(new AskPassRequest("tok", "Password: ")));
        Assert.Equal("typed", await Session("", asked).AnswerAsync(new AskPassRequest("tok", "Password: ")));
        Assert.Equal(2, asked.Count);
    }

    [Fact]
    public async Task Host_key_prompts_and_wrong_tokens_get_no_answer_and_do_not_count()
    {
        var asked = new List<string>();
        var session = new AskPassSession("tok", "s", p => { asked.Add(p); return Task.FromResult<string?>("typed"); }) { MaxAnswers = 1 };
        Assert.Null(await session.AnswerAsync(new AskPassRequest("tok", "Continue connecting (yes/no)? ")));
        Assert.Null(await session.AnswerAsync(new AskPassRequest("nope", "Password: ")));
        Assert.Null(await session.AnswerAsync(new AskPassRequest("", "Password: ")));
        Assert.Empty(asked);
        Assert.Equal("s", await session.AnswerAsync(new AskPassRequest("tok", "Password: ")));
    }

    [Fact]
    public async Task At_most_max_answers_are_given()
    {
        var asked = new List<string>();
        var session = new AskPassSession("tok", null, p => { asked.Add(p); return Task.FromResult<string?>("a"); }) { MaxAnswers = 2 };
        Assert.Equal("a", await session.AnswerAsync(new AskPassRequest("tok", "code: ")));
        Assert.Equal("a", await session.AnswerAsync(new AskPassRequest("tok", "code: ")));
        Assert.Null(await session.AnswerAsync(new AskPassRequest("tok", "code: ")));
        Assert.Equal(2, asked.Count);
    }

    [Fact]
    public async Task A_user_who_cancels_gives_null()
    {
        Assert.Null(await Session(null, [], userAnswer: null).AnswerAsync(new AskPassRequest("tok", "code: ")));
    }
}
