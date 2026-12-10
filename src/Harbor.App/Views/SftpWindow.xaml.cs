using Harbor.App.Infrastructure;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Harbor.App.ViewModels;

namespace Harbor.App.Views;

/// <summary>
/// The SFTP file explorer (SPEC FR-81, FR-82, ADR-0059): one non-modal window per entry and account. Closing it with
/// copies running asks first, then cancels the copies and closes the connection.
/// </summary>
public partial class SftpWindow : Window
{
    private readonly SftpViewModel _viewModel;

    public SftpWindow(SftpViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        UiScaleService.Attach(this); // SPEC FR-77
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.OpenAsync();
        Closing += OnClosing;
        Closed += (_, _) => _ = viewModel.DisposeAsync().AsTask();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        // SPEC FR-82: unfinished copies are cancelled when the window closes anyway.
        if (!_viewModel.ConfirmClose()) e.Cancel = true;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Ctrl+L focuses the path box, like a browser's address bar.
        if (e.Key == Key.L && Keyboard.Modifiers == ModifierKeys.Control)
        {
            PathBox.Focus();
            PathBox.SelectAll();
            e.Handled = true;
        }
    }

    // Ctrl+wheel over a list changes the item size of every explorer window (SPEC FR-84); a plain wheel still scrolls.
    private void List_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        var command = e.Delta > 0 ? _viewModel.ListZoom.ZoomInCommand : _viewModel.ListZoom.ZoomOutCommand;
        if (command.CanExecute(null)) command.Execute(null);
        e.Handled = true;
    }

    private void FileList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        _viewModel.SetSelection(FileList.SelectedItems.OfType<SftpItemViewModel>());

    private void FileList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Only a double-click on a row, not on the header or the scroll bar.
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(FileList, source) is ListViewItem)
            _viewModel.OpenSelectedCommand.Execute(null);
    }

    private void FileList_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = _viewModel.IsReady && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void FileList_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0) await _viewModel.UploadAsync(paths);
    }
}
