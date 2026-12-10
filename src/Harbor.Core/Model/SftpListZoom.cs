namespace Harbor.Core.Model;

/// <summary>
/// Size of the lists in the SFTP file explorer (SPEC FR-84): 70 % to 150 % in 10 % steps, 100 % by default, shared by
/// every explorer window. A stored value outside the range, or not a number, is read as the nearest valid level (or the
/// default).
/// </summary>
public static class SftpListZoom
{
    public const double Default = 1.0;
    public const double Min = 0.7;
    public const double Max = 1.5;
    public const double Step = 0.1;

    public static double Normalize(double zoom) =>
        double.IsFinite(zoom) ? Math.Round(Math.Clamp(zoom, Min, Max), 1, MidpointRounding.AwayFromZero) : Default;

    public static double In(double zoom) => Normalize(Normalize(zoom) + Step);

    public static double Out(double zoom) => Normalize(Normalize(zoom) - Step);

    public static bool IsDefault(double zoom) => Normalize(zoom) == Default;

    /// <summary>The level as a percentage, e.g. <c>120%</c>.</summary>
    public static string Label(double zoom) => $"{(int)Math.Round(Normalize(zoom) * 100)}%";
}
