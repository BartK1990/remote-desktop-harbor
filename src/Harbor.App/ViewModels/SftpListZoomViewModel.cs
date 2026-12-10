using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Levels = Harbor.Core.Model.SftpListZoom;

namespace Harbor.App.ViewModels;

/// <summary>
/// Size of the SFTP explorer's lists (SPEC FR-84): one instance shared by every explorer window, so a change shows in all
/// of them at once; <paramref name="remember"/> keeps each new size in the settings.
/// </summary>
public sealed partial class SftpListZoomViewModel(double zoom, Action<double>? remember = null) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomText), nameof(ZoomToolTip))]
    [NotifyCanExecuteChangedFor(nameof(ZoomInCommand), nameof(ZoomOutCommand), nameof(ResetZoomCommand))]
    private double _zoom = Levels.Normalize(zoom);

    public string ZoomText => Levels.Label(Zoom);

    public string ZoomToolTip => Levels.IsDefault(Zoom)
        ? "Item size: 100% (default)"
        : $"Item size: {ZoomText}. Click to reset to 100% (Ctrl+0)";

    partial void OnZoomChanged(double value) => remember?.Invoke(value);

    private bool CanZoomIn() => Zoom < Levels.Max;
    private bool CanZoomOut() => Zoom > Levels.Min;
    private bool CanResetZoom() => !Levels.IsDefault(Zoom);

    [RelayCommand(CanExecute = nameof(CanZoomIn))]
    private void ZoomIn() => Zoom = Levels.In(Zoom);

    [RelayCommand(CanExecute = nameof(CanZoomOut))]
    private void ZoomOut() => Zoom = Levels.Out(Zoom);

    [RelayCommand(CanExecute = nameof(CanResetZoom))]
    private void ResetZoom() => Zoom = Levels.Default;
}
