using System.IO;
using System.Reflection;

namespace Harbor.App.Infrastructure;

/// <summary>Release version of the running app, from <c>&lt;Version&gt;</c> in Directory.Build.props. See SPEC FR-07, ADR-0043.</summary>
public static class AppInfo
{
    public const string ProductName = "Remote Desktop Harbor";

    /// <summary>Source code, issues and releases. See SPEC FR-45.</summary>
    public const string RepositoryUrl = "https://github.com/BartK1990/remote-desktop-harbor";

    /// <summary>User documentation site (GitHub Pages, ADR-0013).</summary>
    public const string DocumentationUrl = "https://bartk1990.github.io/remote-desktop-harbor/";

    private static readonly string Informational =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>Release version without build metadata, e.g. <c>0.1.0</c>.</summary>
    public static string Version { get; } = Informational.Split('+')[0];

    /// <summary>Short commit hash the build was made from, if the SDK recorded it.</summary>
    public static string? Commit { get; } =
        Informational.Split('+') is [_, var sha, ..] && sha.Length > 0 ? sha[..Math.Min(7, sha.Length)] : null;

    /// <summary>This exe: ssh runs it as its <c>SSH_ASKPASS</c> helper (SPEC FR-78, ADR-0057).</summary>
    public static string ExecutablePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "RemoteDesktopHarbor.exe");

    public static string Title => $"{ProductName} {Version}";

    public static string Description => Commit is null ? $"Version {Version}" : $"Version {Version} (build {Commit})";
}
