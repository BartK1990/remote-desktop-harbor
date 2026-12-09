using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.Versioning;
using Harbor.Core.Ssh;

namespace Harbor.Windows.Ssh;

/// <summary>Finds <c>ssh.exe</c> and reads its version. SPEC FR-79, ADR-0059</summary>
[SupportedOSPlatform("windows")]
public static class SshClientLocator
{
    private static readonly ConcurrentDictionary<(string Path, DateTime Written), Version?> Versions = new();

    /// <summary>The configured client, else the Windows OpenSSH client, else the first <c>ssh.exe</c> in PATH.</summary>
    public static string Find(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var configured = configuredPath.Trim();
            return File.Exists(configured)
                ? configured
                : throw new FileNotFoundException($"The SSH client set in Settings → SSH was not found: {configured}");
        }

        // A 64-bit process sees the real System32, where the optional feature installs OpenSSH.
        var builtIn = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "OpenSSH", "ssh.exe");
        if (File.Exists(builtIn)) return builtIn;

        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var candidate = Path.Combine(directory.Trim('"'), "ssh.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException)
            {
                // An invalid PATH entry is skipped.
            }
        }

        throw new FileNotFoundException("OpenSSH (ssh.exe) was not found. Turn on the Windows optional feature \"OpenSSH Client\", or set Settings → SSH → SSH client.");
    }

    /// <summary>The version <c>ssh -V</c> reports, or <c>null</c> if it cannot be read. Cached per file and write time.</summary>
    public static Version? ReadVersion(string sshPath)
    {
        DateTime written;
        try
        {
            written = File.GetLastWriteTimeUtc(sshPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return Versions.GetOrAdd((sshPath, written), key => Query(key.Path));
    }

    private static Version? Query(string sshPath)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(sshPath)
            {
                ArgumentList = { "-V" },
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (process is null) return null;

            // ssh -V prints to stderr; read both so neither pipe fills up.
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromSeconds(5)))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // It ended meanwhile.
                }

                return null;
            }

            process.WaitForExit(); // flush the redirected streams
            return SshCommandLine.ParseVersion(error.GetAwaiter().GetResult() + "\n" + output.GetAwaiter().GetResult());
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            return null;
        }
    }
}
