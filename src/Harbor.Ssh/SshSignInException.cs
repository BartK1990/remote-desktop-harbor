namespace Harbor.Ssh;

/// <summary>
/// The sign-in cannot succeed: a key cannot be used, the host key is not trusted or the server refused the credentials.
/// The message is meant to be shown to the user. SPEC FR-78, FR-80
/// </summary>
public sealed class SshSignInException : Exception
{
    /// <summary>Creates the exception.</summary>
    public SshSignInException() { }

    /// <summary>Creates the exception with a message.</summary>
    public SshSignInException(string message) : base(message) { }

    /// <summary>Creates the exception with a message and the cause.</summary>
    public SshSignInException(string message, Exception innerException) : base(message, innerException) { }
}
