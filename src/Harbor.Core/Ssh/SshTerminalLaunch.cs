using System.Text.Json;
using System.Text.Json.Serialization;

namespace Harbor.Core.Ssh;

/// <summary>Which terminal opens SSH connections. SPEC FR-83, ADR-0060</summary>
public enum SshTerminal
{
    /// <summary>Harbor's own terminal: the app's exe as a console process joined to an SSH.NET shell.</summary>
    Harbor = 0,

    /// <summary>Windows OpenSSH (<c>ssh.exe</c>, SPEC FR-79).</summary>
    OpenSsh = 1,
}

/// <summary>
/// Everything Harbor's terminal process needs to connect, handed over through a named pipe (never a command line or the
/// environment). <paramref name="Secret"/> is the password or key passphrase and is not part of <see cref="ToString"/>.
/// SPEC FR-83, NFR-12, ADR-0060
/// </summary>
public sealed record SshTerminalLaunch(
    string Host,
    int Port,
    string UserName,
    SshAuthentication Authentication,
    string? KeyFile,
    string? Secret,
    string Title,
    IReadOnlyList<string> KnownHostsFiles)
{
    public override string ToString() => $"SshTerminalLaunch {{ {UserName}@{Host}:{Port}, Authentication = {Authentication} }}"; // keeps the secret out of any accidental log
}

/// <summary>What the terminal process sends to the running app: the one-time token from its environment.</summary>
public sealed record SshTerminalRequest(string Token);

/// <summary>The app's answer: <see cref="Launch"/> is <c>null</c> (and <see cref="Ok"/> false) for a wrong token.</summary>
public sealed record SshTerminalResponse(bool Ok, SshTerminalLaunch? Launch)
{
    public override string ToString() => $"SshTerminalResponse {{ Ok = {Ok} }}";
}

/// <summary>
/// Protocol of the hand-off to Harbor's terminal process: one UTF-8 JSON object per line in each direction, over a pipe
/// open to the current Windows user only (in <c>Harbor.Windows</c>). Same framing and size limit as
/// <see cref="SshAskPass"/>. SPEC FR-83, NFR-12, ADR-0060
/// </summary>
public static class SshTerminalProtocol
{
    /// <summary>Environment variable with the pipe name, set for the terminal process.</summary>
    public const string PipeVariable = "HARBOR_TERMINAL_PIPE";

    /// <summary>Environment variable with the one-time token, set for the terminal process.</summary>
    public const string TokenVariable = "HARBOR_TERMINAL_TOKEN";

    /// <summary>A random pipe name: <c>harbor-terminal-</c> and 16 random bytes as lowercase hex.</summary>
    public static string NewPipeName() => "harbor-terminal-" + SshAskPass.NewPipeName()["harbor-askpass-".Length..];

    public static Task WriteRequestAsync(Stream stream, SshTerminalRequest request, CancellationToken ct) =>
        SshAskPass.WriteAsync(stream, JsonSerializer.SerializeToUtf8Bytes(request, SshTerminalJsonContext.Default.SshTerminalRequest), ct);

    /// <summary>The next request, or <c>null</c> at end of stream, when too long or malformed.</summary>
    public static async Task<SshTerminalRequest?> ReadRequestAsync(Stream stream, CancellationToken ct) =>
        SshAskPass.Deserialize(await SshAskPass.ReadLineAsync(stream, ct).ConfigureAwait(false), SshTerminalJsonContext.Default.SshTerminalRequest)
            is { Token: not null } r ? r : null;

    public static Task WriteResponseAsync(Stream stream, SshTerminalResponse response, CancellationToken ct) =>
        SshAskPass.WriteAsync(stream, JsonSerializer.SerializeToUtf8Bytes(response, SshTerminalJsonContext.Default.SshTerminalResponse), ct);

    /// <summary>The next response, or <c>null</c> at end of stream, when too long or malformed.</summary>
    public static async Task<SshTerminalResponse?> ReadResponseAsync(Stream stream, CancellationToken ct) =>
        SshAskPass.Deserialize(await SshAskPass.ReadLineAsync(stream, ct).ConfigureAwait(false), SshTerminalJsonContext.Default.SshTerminalResponse)
            is { Launch: null or { Host: not null, UserName: not null, Title: not null, KnownHostsFiles: not null } } r && r.Ok == (r.Launch is not null) ? r : null;
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(SshTerminalRequest))]
[JsonSerializable(typeof(SshTerminalResponse))]
internal sealed partial class SshTerminalJsonContext : JsonSerializerContext;
