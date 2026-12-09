using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Harbor.Core.Ssh;

/// <summary>What an askpass prompt of ssh is about. SPEC FR-79</summary>
public enum AskPassPromptKind
{
    Password,
    Passphrase,
    HostKey,
    Other,
}

/// <summary>What the askpass helper sends to the running app: the one-time token and the prompt ssh passed to it.</summary>
public sealed record AskPassRequest(string Token, string Prompt);

/// <summary>The app's answer: <see cref="Ok"/> false = no answer (ssh then fails the prompt).</summary>
public sealed record AskPassResponse(bool Ok, string? Answer)
{
    public override string ToString() => $"AskPassResponse {{ Ok = {Ok} }}"; // keeps the answer out of any accidental log
}

/// <summary>
/// Protocol and rules of the <c>SSH_ASKPASS</c> hand-off between ssh.exe's askpass helper (the app started in helper
/// mode) and the running app. The transport (a named pipe open to the current user) lives in <c>Harbor.Windows</c>;
/// messages are one UTF-8 JSON object per line. SPEC FR-79, NFR-12, ADR-0059
/// </summary>
public static class SshAskPass
{
    /// <summary>Environment variable with the pipe name, set for the ssh child.</summary>
    public const string PipeVariable = "HARBOR_ASKPASS_PIPE";

    /// <summary>Environment variable with the one-time token, set for the ssh child.</summary>
    public const string TokenVariable = "HARBOR_ASKPASS_TOKEN";

    /// <summary>Longest message accepted, in bytes.</summary>
    public const int MaxMessageBytes = 64 * 1024;

    /// <summary>A random one-time token: 32 bytes as lowercase hex.</summary>
    public static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    /// <summary>A random pipe name: <c>harbor-askpass-</c> and 16 random bytes as lowercase hex.</summary>
    public static string NewPipeName() => "harbor-askpass-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    /// <summary>
    /// What <paramref name="prompt"/> asks for. Host key questions (<c>yes/no</c>, <c>fingerprint</c>) come first so
    /// they are never answered with a password.
    /// </summary>
    public static AskPassPromptKind Classify(string prompt)
    {
        prompt ??= "";
        if (Has(prompt, "yes/no") || Has(prompt, "fingerprint")) return AskPassPromptKind.HostKey;
        if (Has(prompt, "passphrase")) return AskPassPromptKind.Passphrase;
        if (Has(prompt, "password")) return AskPassPromptKind.Password;
        return AskPassPromptKind.Other;

        static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);
    }

    public static Task WriteRequestAsync(Stream stream, AskPassRequest request, CancellationToken ct) =>
        WriteAsync(stream, JsonSerializer.SerializeToUtf8Bytes(request, AskPassJsonContext.Default.AskPassRequest), ct);

    /// <summary>The next request, or <c>null</c> at end of stream, when too long or malformed.</summary>
    public static async Task<AskPassRequest?> ReadRequestAsync(Stream stream, CancellationToken ct) =>
        Deserialize(await ReadLineAsync(stream, ct).ConfigureAwait(false), AskPassJsonContext.Default.AskPassRequest) is { Token: not null, Prompt: not null } r ? r : null;

    public static Task WriteResponseAsync(Stream stream, AskPassResponse response, CancellationToken ct) =>
        WriteAsync(stream, JsonSerializer.SerializeToUtf8Bytes(response, AskPassJsonContext.Default.AskPassResponse), ct);

    /// <summary>The next response, or <c>null</c> at end of stream, when too long or malformed.</summary>
    public static async Task<AskPassResponse?> ReadResponseAsync(Stream stream, CancellationToken ct) =>
        Deserialize(await ReadLineAsync(stream, ct).ConfigureAwait(false), AskPassJsonContext.Default.AskPassResponse);

    internal static T? Deserialize<T>(byte[]? line, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info) where T : class
    {
        if (line is null) return null;
        try
        {
            return JsonSerializer.Deserialize(line, info);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static async Task WriteAsync(Stream stream, byte[] json, CancellationToken ct)
    {
        var message = new byte[json.Length + 1];
        json.CopyTo(message, 0);
        message[^1] = (byte)'\n';
        await stream.WriteAsync(message, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    // Reads one byte at a time so nothing after the newline is consumed (the pipe carries one message per direction).
    internal static async Task<byte[]?> ReadLineAsync(Stream stream, CancellationToken ct)
    {
        var buffer = new List<byte>();
        var one = new byte[1];
        while (true)
        {
            var read = await stream.ReadAsync(one, ct).ConfigureAwait(false);
            if (read == 0) return null;
            if (one[0] == (byte)'\n') return buffer.ToArray();
            if (buffer.Count >= MaxMessageBytes) return null;
            buffer.Add(one[0]);
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(AskPassRequest))]
[JsonSerializable(typeof(AskPassResponse))]
internal sealed partial class AskPassJsonContext : JsonSerializerContext;

/// <summary>
/// The answers of one ssh launch: the stored secret once for a password or passphrase prompt, the user for anything
/// else, nothing for host key questions (the app checks host keys itself, SPEC FR-80) or a wrong token. At most
/// <see cref="MaxAnswers"/> requests are answered. Thread-safe. SPEC FR-79
/// </summary>
public sealed class AskPassSession(string token, string? secret, Func<string, Task<string?>> askUser)
{
    private readonly object gate = new();
    private readonly byte[] tokenBytes = Encoding.UTF8.GetBytes(token);
    private bool secretUsed;
    private int answered;

    /// <summary>Requests answered before every further one is refused.</summary>
    public int MaxAnswers { get; init; } = 5;

    /// <summary>The answer to <paramref name="request"/>, or <c>null</c> for none.</summary>
    public async Task<string?> AnswerAsync(AskPassRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CryptographicOperations.FixedTimeEquals(tokenBytes, Encoding.UTF8.GetBytes(request.Token ?? ""))) return null;

        var kind = SshAskPass.Classify(request.Prompt);
        string? fromSecret = null;
        lock (gate)
        {
            if (answered >= MaxAnswers) return null;
            if (kind == AskPassPromptKind.HostKey) return null;
            answered++;
            if (kind is AskPassPromptKind.Password or AskPassPromptKind.Passphrase && !secretUsed && !string.IsNullOrEmpty(secret))
            {
                secretUsed = true;
                fromSecret = secret;
            }
        }

        return fromSecret ?? await askUser(request.Prompt).ConfigureAwait(false);
    }
}
