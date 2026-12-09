namespace Harbor.Core.Model;

/// <summary>
/// Size of the app's text and icons (SPEC FR-77, ADR-0058): 100 % (default), 110 %, 125 % or 150 %, on top of the
/// Windows display scale. A stored value that is not one of them is read as the nearest one (or the default).
/// </summary>
public static class UiScale
{
    public const double Default = 1.0;

    /// <summary>The sizes offered in Settings → Appearance, smallest first.</summary>
    public static IReadOnlyList<double> Levels { get; } = [1.0, 1.1, 1.25, 1.5];

    public static double Normalize(double scale) =>
        double.IsFinite(scale) ? Levels.MinBy(level => Math.Abs(level - scale)) : Default;

    /// <summary>The size as a percentage, e.g. <c>125%</c>, with <i>(default)</i> after 100 %.</summary>
    public static string Label(double scale)
    {
        var percent = (int)Math.Round(Normalize(scale) * 100);
        return percent == 100 ? "100% (default)" : $"{percent}%";
    }

    /// <summary>
    /// A window's size at <paramref name="scale"/> from its designed size, no larger than <paramref name="limit"/> (the
    /// screen's work area); never smaller than the designed size.
    /// </summary>
    public static double Fit(double designed, double scale, double limit) =>
        Math.Max(Math.Min(designed * Normalize(scale), limit), Math.Min(designed, limit));
}

/// <summary>One size of text and icons as Settings offers it (SPEC FR-77).</summary>
public sealed record UiScaleOption(double Scale, string Label)
{
    public static IReadOnlyList<UiScaleOption> All { get; } = [.. UiScale.Levels.Select(l => new UiScaleOption(l, UiScale.Label(l)))];

    /// <summary>The option for a stored scale (the nearest one).</summary>
    public static UiScaleOption Of(double scale) => All.First(o => o.Scale == UiScale.Normalize(scale));

    public override string ToString() => Label;
}
