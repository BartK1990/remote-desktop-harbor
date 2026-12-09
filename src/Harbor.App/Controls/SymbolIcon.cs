using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Harbor.App.Controls;

/// <summary>
/// An icon drawn from a shared vector outline (<see cref="SymbolGeometry"/>) instead of an icon font, so it shows on
/// every Windows version. Like a font glyph it takes its colour from the text colour it sits in
/// (<see cref="Foreground"/> is inherited), and <see cref="Size"/> plays the part of the font size.
/// SPEC NFR-07, ADR-0056
/// </summary>
public sealed class SymbolIcon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(SymbolKind), typeof(SymbolIcon),
        new FrameworkPropertyMetadata(SymbolKind.Add, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(SymbolIcon),
        new FrameworkPropertyMetadata(13d, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(SymbolIcon),
        new FrameworkPropertyMetadata(SystemColors.ControlTextBrush,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    static SymbolIcon()
    {
        // Whole-pixel placement keeps the outline as crisp as it can be at small sizes.
        UseLayoutRoundingProperty.OverrideMetadata(typeof(SymbolIcon), new FrameworkPropertyMetadata(true));
        SnapsToDevicePixelsProperty.OverrideMetadata(typeof(SymbolIcon), new FrameworkPropertyMetadata(true));
    }

    public SymbolKind Kind
    {
        get => (SymbolKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>Width and height in device-independent pixels, like the font size of a glyph.</summary>
    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    protected override Size ArrangeOverride(Size finalSize) => new(Size, Size);

    protected override void OnRender(DrawingContext drawingContext)
    {
        var scale = Size / SymbolGeometry.GridSize;
        drawingContext.PushTransform(new ScaleTransform(scale, scale));
        drawingContext.DrawGeometry(Foreground, null, SymbolGeometry.Get(Kind));
        drawingContext.Pop();
    }
}
