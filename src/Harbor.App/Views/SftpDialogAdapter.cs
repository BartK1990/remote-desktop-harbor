using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using Harbor.App.ViewModels;
using Microsoft.Win32;

namespace Harbor.App.Views;

/// <summary>The dialogs of the SFTP explorer (SPEC FR-81, FR-53, ADR-0059), shown over the explorer window.</summary>
public sealed class SftpDialogAdapter(Window? owner = null) : ISftpDialogs
{
    /// <summary>The window the dialogs open over; may be set after construction (the window needs the view model first).</summary>
    public Window? Owner { get; set; } = owner;

    public string[]? PickFilesToUpload()
    {
        var dialog = new OpenFileDialog { Multiselect = true, Title = "Files to upload" };
        return (Owner is null ? dialog.ShowDialog() : dialog.ShowDialog(Owner)) == true ? dialog.FileNames : null;
    }

    public string? PickFolder(string title, string? initial)
    {
        var dialog = new OpenFolderDialog { Title = title, InitialDirectory = initial ?? "" };
        return (Owner is null ? dialog.ShowDialog() : dialog.ShowDialog(Owner)) == true ? dialog.FolderName : null;
    }

    public string? AskName(string title, string label, string initial) => NameInputWindow.Ask(Owner, title, label, initial);

    public bool ConfirmRisky(string title, string message, string confirmText) =>
        MessageWindow.Show(Owner, title, message, MessageKind.Risky, confirmText, "Cancel");

    public void ShowError(string title, string message) => MessageWindow.Show(Owner, title, message, MessageKind.Error);

    public void ShowInExplorer(string path, bool selectFile)
    {
        // SPEC FR-82: explorer.exe /select,"<file>" opens the file's folder with the file selected.
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe", selectFile ? $"/select,\"{path}\"" : $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            ShowError("Could not open File Explorer", ex.Message);
        }
    }
}
