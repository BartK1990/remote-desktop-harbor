using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;
using Harbor.Core.Model;

namespace Harbor.App.Infrastructure;

/// <summary>
/// Applies the size of text and icons (SPEC FR-77, ADR-0058): every window's content gets one shared
/// <see cref="ScaleTransform"/> as its layout transform, so text, icons, padding and controls grow together and stay sharp
/// (pop-ups, menus and tool tips follow the element they open from). The custom title bar's drag area, the window's
/// minimum size and, when it opens, its size grow with it. A change applies to the open windows at once; their size is
/// left as it is.
/// </summary>
public static class UiScaleService
{
    private static readonly ConditionalWeakTable<Window, Designed> DesignedSizes = [];
    private static ScaleTransform? _transform; // made by the first window, on the UI thread

    /// <summary>The scale in use, e.g. 1.25.</summary>
    public static double Current { get; private set; } = UiScale.Default;

    public static void Apply(double scale)
    {
        scale = UiScale.Normalize(scale);
        if (scale == Current) return;
        Current = scale;
        if (_transform is null || !_transform.CheckAccess()) return; // no window yet: the first one takes the scale
        _transform.ScaleX = scale;
        _transform.ScaleY = scale;
        if (Application.Current is not { } app) return;
        foreach (Window window in app.Windows)
        {
            if (DesignedSizes.TryGetValue(window, out var designed)) ApplyLimits(window, designed);
        }
    }

    /// <summary>
    /// Scales a window's content; called by every window of the app right after <c>InitializeComponent</c>, so the window
    /// is sized (and then centred) at the scale before it is shown.
    /// </summary>
    public static void Attach(Window window)
    {
        if (window.Content is not FrameworkElement content || DesignedSizes.TryGetValue(window, out _)) return;

        var chrome = WindowChrome.GetWindowChrome(window);
        var designed = new Designed(window.MinWidth, window.MinHeight, chrome?.CaptionHeight ?? 0);
        DesignedSizes.Add(window, designed);
        _transform ??= new ScaleTransform(Current, Current);
        content.LayoutTransform = _transform;
        ApplyLimits(window, designed);

        // The window opens larger by the scale (within the screen); a width or height that follows the content already does.
        if (Current == UiScale.Default) return;
        var area = SystemParameters.WorkArea;
        if (window.SizeToContent is not (SizeToContent.Width or SizeToContent.WidthAndHeight) && !double.IsNaN(window.Width))
        {
            window.Width = UiScale.Fit(window.Width, Current, area.Width);
        }

        if (window.SizeToContent is not (SizeToContent.Height or SizeToContent.WidthAndHeight) && !double.IsNaN(window.Height))
        {
            window.Height = UiScale.Fit(window.Height, Current, area.Height);
        }
    }

    private static void ApplyLimits(Window window, Designed designed)
    {
        var area = SystemParameters.WorkArea;
        if (designed.MinWidth > 0) window.MinWidth = UiScale.Fit(designed.MinWidth, Current, area.Width);
        if (designed.MinHeight > 0) window.MinHeight = UiScale.Fit(designed.MinHeight, Current, area.Height);
        if (designed.CaptionHeight > 0 && WindowChrome.GetWindowChrome(window) is { } chrome)
        {
            chrome.CaptionHeight = designed.CaptionHeight * Current; // the title bar's drag area matches its scaled height
        }
    }

    private sealed record Designed(double MinWidth, double MinHeight, double CaptionHeight);
}
