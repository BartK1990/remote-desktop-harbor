using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CommunityToolkit.Mvvm.Input;
using Harbor.App.Infrastructure;
using Harbor.App.ViewModels;

namespace Harbor.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _disposed;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        UiScaleService.Attach(this); // SPEC FR-77
        DataContext = _viewModel = viewModel;
        Title = Infrastructure.AppInfo.Title;
        FocusSearchCommand = new RelayCommand(() => { SearchBox.Focus(); SearchBox.SelectAll(); });
        ApplyListPaneWidth(viewModel.ListPaneWidth);
        Loaded += OnLoaded;
        viewModel.PropertyChanged += ViewModel_PropertyChanged;
    }

    // Quick connect (SPEC FR-48): focus the query when the palette opens, and the list when it closes.
    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.IsQuickConnectOpen)) return;
        // Focus the query at once, so keys typed right after Ctrl+K land in it (they reached the tree search box when
        // focus moved only on a later dispatcher pass); the posted call below covers a box not laid out yet.
        if (_viewModel.IsQuickConnectOpen)
        {
            QuickConnectOverlay.UpdateLayout();
            QuickBox.Focus();
        }

        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (_viewModel.IsQuickConnectOpen)
            {
                QuickBox.Focus();
                QuickBox.SelectAll();
            }
            else if (_viewModel.SelectedNode is { } node && EntryTree.ItemContainerGenerator.ContainerFromItem(node) is TreeViewItem row)
            {
                row.Focus();
            }
            else
            {
                EntryTree.Focus();
            }
        });
    }

    private void QuickBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down or Key.Up when QuickList.Items.Count > 0:
                var index = QuickList.SelectedIndex + (e.Key == Key.Down ? 1 : -1);
                QuickList.SelectedIndex = Math.Clamp(index, 0, QuickList.Items.Count - 1);
                QuickList.ScrollIntoView(QuickList.SelectedItem);
                break;
            case Key.Enter when Keyboard.Modifiers.HasFlag(ModifierKeys.Shift):
                _viewModel.QuickConnectRevealCommand.Execute(null);
                break;
            case Key.Enter:
                _viewModel.QuickConnectAcceptCommand.Execute(null);
                break;
            case Key.Escape:
                _viewModel.CloseQuickConnectCommand.Execute(null);
                break;
            // Copy or edit the highlighted result without connecting (SPEC FR-48).
            case Key.C or Key.U or Key.H when Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift):
                _ = _viewModel.RunQuickActionAsync(e.Key switch
                {
                    Key.C => QuickAction.CopyPassword,
                    Key.U => QuickAction.CopyUserName,
                    _ => QuickAction.CopyHost,
                });
                break;
            case Key.F2:
                _ = _viewModel.RunQuickActionAsync(QuickAction.Edit);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void QuickList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (QuickList.SelectedItem is not null) _viewModel.QuickConnectAcceptCommand.Execute(null);
    }

    // A click on the dimmed window closes the palette; a click inside it does not.
    private void QuickConnectOverlay_MouseDown(object sender, MouseButtonEventArgs e) => _viewModel.CloseQuickConnectCommand.Execute(null);

    private void QuickConnectPanel_MouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

    public IRelayCommand FocusSearchCommand { get; }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        await _viewModel.InitializeAsync(() => handle, PromptPassphrase);
        SearchBox.Focus();
    }

    /// <summary>Called from a background thread while the shared vault key is unwrapped.</summary>
    private string? PromptPassphrase(bool isNewVault) =>
        Dispatcher.Invoke(() =>
        {
            var dialog = new PassphraseWindow(isNewVault) { Owner = this };
            return dialog.ShowDialog() == true ? dialog.Passphrase : null;
        });

    private void EntryTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e) =>
        _viewModel.SelectFromTree(e.NewValue as TreeNodeViewModel);

    // Keeps a row selected from code (e.g. after saving) in view.
    private void EntryTree_ItemSelected(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is TreeViewItem item) item.BringIntoView();
    }

    private void EntryTree_PreviewMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Double-clicking a folder toggles it (built into TreeViewItem); an entry or account row connects. Handled in the
        // preview phase so an entry with account rows connects instead of expanding (SPEC FR-09).
        // A quick double click on the expand arrow only toggles the row.
        if (RowAt(e.OriginalSource, out var onExpander)?.DataContext is EntryViewModel or AccountViewModel or EntryLinkViewModel && !onExpander
            && _viewModel.ConnectCommand.CanExecute(null))
        {
            _viewModel.ConnectCommand.Execute(null);
            e.Handled = true;
        }
    }

    // List pane width (SPEC FR-56): kept as the list's share of the two panes, so it fits any window size.
    private void ApplyListPaneWidth(double share)
    {
        ListColumn.Width = new GridLength(share, GridUnitType.Star);
        DetailsColumn.Width = new GridLength(1 - share, GridUnitType.Star);
    }

    // Read when the window closes, so moving the splitter with the mouse or the keyboard both count.
    private void RememberListPaneWidth()
    {
        if (ListColumn.ActualWidth > 0 && DetailsColumn.ActualWidth > 0)
            _viewModel.ListPaneWidth = Core.Model.ListPaneWidth.FromWidths(ListColumn.ActualWidth, DetailsColumn.ActualWidth);
    }

    private void PaneSplitter_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        _viewModel.ListPaneWidth = Core.Model.ListPaneWidth.Default;
        ApplyListPaneWidth(_viewModel.ListPaneWidth);
        e.Handled = true;
    }

    // Ctrl+wheel over the tree changes the entry list size (SPEC FR-55, ADR-0034); a plain wheel still scrolls.
    private void EntryTree_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        var command = e.Delta > 0 ? _viewModel.ZoomTreeInCommand : _viewModel.ZoomTreeOutCommand;
        if (command.CanExecute(null)) command.Execute(null);
        e.Handled = true;
    }

    private void EntryTree_KeyDown(object sender, KeyEventArgs e)
    {
        // Del deletes the selected entry, after confirmation (SPEC FR-47).
        if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None && _viewModel.DeleteCommand.CanExecute(null))
        {
            _viewModel.DeleteCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // Alt+Up / Alt+Down move the selected entry or folder in the manual order (SPEC FR-72); the row keeps the focus.
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Keyboard.Modifiers == ModifierKeys.Alt && key is Key.Up or Key.Down)
        {
            var command = key == Key.Up ? _viewModel.MoveUpCommand : _viewModel.MoveDownCommand;
            if (command.CanExecute(null))
            {
                command.Execute(null);
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, FocusSelectedRow);
            }

            e.Handled = true;
            return;
        }

        if (e.Key != Key.Enter) return;
        if (_viewModel.SelectedNode is FolderViewModel folder)
        {
            folder.IsExpanded = !folder.IsExpanded;
            e.Handled = true;
        }
        else if (_viewModel.SelectedNode is SmartGroupViewModel group) // SPEC FR-62
        {
            group.IsExpanded = !group.IsExpanded;
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Shift && _viewModel.ConnectOtherWayCommand.CanExecute(null))
        {
            _viewModel.ConnectOtherWayCommand.Execute(null); // SPEC FR-67: Harbor's window or mstsc, the other way
            e.Handled = true;
        }
        else if (_viewModel.ConnectCommand.CanExecute(null))
        {
            _viewModel.ConnectCommand.Execute(null);
            e.Handled = true;
        }
    }

    // Right-click selects the row under the mouse, so the context menu acts on it.
    private void EntryTree_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (RowAt(e.OriginalSource) is { } row)
        {
            row.Focus();
            row.IsSelected = true;
        }
    }

    // The arrow next to Connect lists the entry's accounts; picking one connects with it (SPEC FR-09, FR-47).
    private void AccountsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Selected is not { } entry) return;
        var menu = new ContextMenu { PlacementTarget = AccountsButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var account in entry.Children.OfType<AccountViewModel>())
        {
            menu.Items.Add(new MenuItem
            {
                Header = $"Connect as {account.Name}",
                Command = _viewModel.ConnectAsCommand,
                CommandParameter = account,
                IsChecked = ReferenceEquals(account, _viewModel.SelectedAccount),
            });
        }

        menu.IsOpen = true;
    }

    private void MoreButton_Click(object sender, RoutedEventArgs e) => OpenButtonMenu(MoreButton);

    // SPEC FR-68: Export backup… / Restore backup…
    private void BackupButton_Click(object sender, RoutedEventArgs e) => OpenButtonMenu(BackupButton);

    /// <summary>Opens the context menu of <paramref name="button"/> below it, as a drop-down.</summary>
    private void OpenButtonMenu(Button button)
    {
        if (button.ContextMenu is not { } menu) return;
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.DataContext = DataContext;
        menu.IsOpen = true;
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Down) return;
        // Down moves from the search box into the tree, onto the selected row or the first one.
        var row = _viewModel.SelectedNode is { } node && EntryTree.ItemContainerGenerator.ContainerFromItem(node) is TreeViewItem selected
            ? selected
            : EntryTree.ItemContainerGenerator.ContainerFromIndex(0) as TreeViewItem;
        if (row is null) return;
        row.Focus();
        row.IsSelected = true;
        e.Handled = true;
    }

    // ------------------------------------------------------------------ drag and drop in manual order (SPEC FR-72)

    private Point? _dragStart;
    private TreeNodeViewModel? _dragRow;
    private DropMarker? _dropMarker;

    private void EntryTree_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var row = RowAt(e.OriginalSource, out var onExpander);
        (_dragRow, _dragStart) = row is { DataContext: TreeNodeViewModel node } && !onExpander
            ? (node, e.GetPosition(EntryTree))
            : ((TreeNodeViewModel?)null, (Point?)null);
    }

    private void EntryTree_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragRow is not { } row || _dragStart is not { } start) return;
        var moved = e.GetPosition(EntryTree) - start;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        (_dragRow, _dragStart) = (null, null);
        if (!_viewModel.CanDrag(row)) return;
        try
        {
            DragDrop.DoDragDrop(EntryTree, new DataObject(typeof(TreeNodeViewModel), row), DragDropEffects.Move);
        }
        finally
        {
            ClearDropMarker();
        }
    }

    private void EntryTree_DragOver(object sender, DragEventArgs e)
    {
        if (DropTarget(e) is ({ }, { } row, { }, var after))
        {
            e.Effects = DragDropEffects.Move;
            ShowDropMarker(row, after);
        }
        else
        {
            e.Effects = DragDropEffects.None;
            ClearDropMarker();
        }

        ScrollWhileDragging(e.GetPosition(EntryTree).Y);
        e.Handled = true;
    }

    private void EntryTree_DragLeave(object sender, DragEventArgs e) => ClearDropMarker();

    private void EntryTree_Drop(object sender, DragEventArgs e)
    {
        ClearDropMarker();
        if (DropTarget(e) is not ({ } source, { }, { } target, var after)) return;
        _viewModel.Drop(source, target, after);
        e.Handled = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, FocusSelectedRow);
    }

    /// <summary>
    /// The dragged row, the row under the mouse and whether it goes after it (lower half of that row's own line), when
    /// the dragged row may be dropped there: next to a sibling of the same kind.
    /// </summary>
    private (TreeNodeViewModel Source, TreeViewItem Row, TreeNodeViewModel Target, bool After)? DropTarget(DragEventArgs e)
    {
        if (e.Data.GetData(typeof(TreeNodeViewModel)) is not TreeNodeViewModel source
            || RowAt(e.OriginalSource) is not { DataContext: TreeNodeViewModel target } row
            || !_viewModel.CanDrop(source, target)) return null;
        var line = row.Template?.FindName("Row", row) as FrameworkElement ?? row;
        var after = e.GetPosition(line).Y > line.ActualHeight / 2;
        return (source, row, target, after);
    }

    private void ShowDropMarker(TreeViewItem row, bool after)
    {
        if (_dropMarker is { } current && ReferenceEquals(current.AdornedElement, row) && current.After == after) return;
        ClearDropMarker();
        if (AdornerLayer.GetAdornerLayer(row) is not { } layer) return;
        var brush = TryFindResource("AccentFillColorDefaultBrush") as Brush ?? SystemColors.HighlightBrush;
        _dropMarker = new DropMarker(row, after, brush);
        layer.Add(_dropMarker);
    }

    private void ClearDropMarker()
    {
        if (_dropMarker is null) return;
        AdornerLayer.GetAdornerLayer(_dropMarker.AdornedElement)?.Remove(_dropMarker);
        _dropMarker = null;
    }

    /// <summary>Scrolls the tree while a row is dragged near its top or bottom edge.</summary>
    private void ScrollWhileDragging(double y)
    {
        const double edge = 24;
        if (FindScrollViewer(EntryTree) is not { } scroll) return;
        if (y < edge) scroll.LineUp();
        else if (y > EntryTree.ActualHeight - edge) scroll.LineDown();
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is ScrollViewer scroll) return scroll;
            if (FindScrollViewer(child) is { } found) return found;
        }

        return null;
    }

    /// <summary>A line above or below a tree row where a dragged row will go.</summary>
    private sealed class DropMarker(TreeViewItem row, bool after, Brush brush) : Adorner(row)
    {
        public bool After { get; } = after;

        protected override void OnRender(DrawingContext drawingContext)
        {
            // After an expanded folder the line goes below its children: the row moves after the whole folder.
            var y = After ? AdornedElement.RenderSize.Height - 1 : 1;
            drawingContext.DrawRectangle(brush, null, new Rect(4, y - 1, Math.Max(0, AdornedElement.RenderSize.Width - 8), 2));
        }
    }

    // The arrow buttons above the tree (SPEC FR-72): keep the moved row focused, as Alt+Up / Alt+Down do.
    private void MoveButton_Click(object sender, RoutedEventArgs e) =>
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, FocusSelectedRow);

    /// <summary>Focuses the selected row, wherever it is in the tree (its container may be new after a move).</summary>
    private void FocusSelectedRow()
    {
        if (_viewModel.SelectedNode is { } node && ContainerOf(EntryTree, node) is { } row) row.Focus();
    }

    private static TreeViewItem? ContainerOf(ItemsControl parent, object item)
    {
        if (parent.ItemContainerGenerator.ContainerFromItem(item) is TreeViewItem direct) return direct;
        foreach (var child in parent.Items)
        {
            if (parent.ItemContainerGenerator.ContainerFromItem(child) is TreeViewItem { IsExpanded: true } container
                && ContainerOf(container, item) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static TreeViewItem? RowAt(object source) => RowAt(source, out _);

    private static TreeViewItem? RowAt(object source, out bool onExpander)
    {
        onExpander = false;
        for (var d = source as DependencyObject; d is not null && d is not TreeView;
             d = d is Visual or Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is TreeViewItem item) return item;
            if (d is System.Windows.Controls.Primitives.ToggleButton) onExpander = true;
        }

        return null;
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_disposed) return;

        // Presence is published by this app; closing it ends the "in use" records (SPEC FR-34, FR-37).
        if (_viewModel.ActiveLaunchCount > 0 && !MessageWindow.Show(this, "Sessions still open",
                $"{_viewModel.ActiveLaunchCount} Remote Desktop session(s) started from this app are still open. " +
                (_viewModel.PublishesPresence
                    ? "After closing, other users will no longer see them as in use. Close anyway?"
                    : "After closing, they will no longer be shown as in use. Close anyway?"),
                MessageKind.Risky, "Close anyway", "Cancel"))
        {
            e.Cancel = true;
            return;
        }

        // SPEC FR-61: unfinished transfers are paused and resume from where they stopped on the next start.
        if (_viewModel.ActiveTransferCount > 0 && !MessageWindow.Show(this, "Transfers still running",
                $"{_viewModel.ActiveTransferCount} file transfer(s) are not finished. They are paused and can be resumed where they " +
                "stopped the next time you open File transfer. Close anyway?",
                MessageKind.Risky, "Close anyway", "Cancel"))
        {
            e.Cancel = true;
            return;
        }

        e.Cancel = true;
        RememberListPaneWidth();
        await _viewModel.DisposeAsync();
        _disposed = true;
        // DisposeAsync often completes synchronously, so we may still be inside this Closing event, where Close()
        // throws "Cannot ... Close ... while a Window is closing". Close again once the event has finished.
        _ = Dispatcher.BeginInvoke(Close);
    }
}
