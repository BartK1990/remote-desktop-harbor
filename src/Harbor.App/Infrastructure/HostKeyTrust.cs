using System.IO;
using Harbor.App.ViewModels;
using Harbor.Core.Model;
using Harbor.Core.Ssh;
using Harbor.Ssh;

namespace Harbor.App.Infrastructure;

/// <summary>
/// Checks the SSH host key of an entry before the terminal or the file explorer signs in, and asks the user about new or
/// changed keys (SPEC FR-79, ADR-0057). The key is looked up in the app's own <c>ssh\known_hosts</c> and in the user's
/// <c>%USERPROFILE%\.ssh\known_hosts</c>; trusted keys are written to the app's file only.
/// </summary>
internal sealed class HostKeyTrust(IDialogService dialogs)
{
    /// <summary>The known hosts files ssh and the app share: the app's own file first, then the user's.</summary>
    public static IReadOnlyList<string> KnownHostsFiles { get; } =
        [AppPaths.KnownHostsFile, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh", "known_hosts")];

    /// <summary>
    /// <c>true</c> when the host's key is known or the user trusted it; <c>false</c> (after telling the user why, when it
    /// is not a plain Cancel) when the connection must not go on.
    /// </summary>
    /// <remarks>
    /// The key trusted is exactly the one compared; a different key between this check and ssh's own is caught by ssh
    /// (<c>StrictHostKeyChecking=yes</c>).
    /// </remarks>
    public async Task<bool> EnsureAsync(ConnectionEntry entry, CancellationToken cancellationToken = default)
    {
        var host = entry.Host?.Trim() ?? "";
        var port = entry.Port;
        var name = $"{host}:{port}";

        var known = KnownHosts.Load(KnownHostsFiles);
        ServerHostKey key;
        try
        {
            key = await SshHostKeyReader.ReadAsync(host, port, known.KeyTypesFor(host, port), cancellationToken).ConfigureAwait(true);
        }
        catch (IOException ex)
        {
            Log.Error("SSH host key could not be read", ex);
            dialogs.ShowError("Could not reach the SSH server", ex.Message);
            return false;
        }

        var check = HostKeyPolicy.Evaluate(known, host, port, key, AppPaths.KnownHostsFile);
        switch (check.Status)
        {
            case HostKeyStatus.Known:
                return true;

            case HostKeyStatus.Unknown:
                if (!dialogs.ConfirmRisky("Trust this host?",
                        $"{name} is not known yet.{Nl}{Nl}Key: {key.KeyType}{Nl}Fingerprint: {key.Fingerprint}{Nl}{Nl}" +
                        "Compare the fingerprint with the one the server's administrator gives you.",
                        "Trust and connect"))
                {
                    return false;
                }

                return Save(() => KnownHosts.Append(AppPaths.KnownHostsFile, host, port, key.KeyType, key.Key));

            case HostKeyStatus.Changed:
                var old = string.Join(Nl + "       ", check.ExistingFingerprints);
                if (!check.ChangedInOwnFile)
                {
                    dialogs.ShowError("Host key changed",
                        $"WARNING: the host key of {name} has changed.{Nl}{Nl}Known: {old}{Nl}Now: {key.Fingerprint}{Nl}{Nl}" +
                        $"The known key is in {KnownHostsFiles[1]}, which Harbor never changes. Remove the old line there if you trust the new key, then connect again.");
                    return false;
                }

                if (!dialogs.ConfirmRisky("Host key changed",
                        $"WARNING: the host key of {name} has changed.{Nl}{Nl}Known: {old}{Nl}Now: {key.Fingerprint}{Nl}{Nl}" +
                        "This can mean the server was reinstalled, or that someone is intercepting the connection.",
                        "Replace the key and connect"))
                {
                    return false;
                }

                return Save(() => KnownHosts.Replace(AppPaths.KnownHostsFile, host, port, key.KeyType, key.Key));

            default: // Revoked
                dialogs.ShowError("Host key revoked",
                    $"The key {key.Fingerprint} of {name} is listed as revoked in a known_hosts file. Harbor will not connect to it.");
                return false;
        }
    }

    private bool Save(Action write)
    {
        try
        {
            write();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("SSH known hosts file could not be written", ex);
            dialogs.ShowError("Could not save the host key", ex.Message);
            return false;
        }
    }

    private static string Nl => Environment.NewLine;
}
