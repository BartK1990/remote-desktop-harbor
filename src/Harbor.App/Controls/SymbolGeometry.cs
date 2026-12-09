using System.Windows.Media;

namespace Harbor.App.Controls;

/// <summary>The icons the app draws (<see cref="SymbolIcon"/>). SPEC NFR-07, ADR-0056</summary>
public enum SymbolKind
{
    Add,
    ArrowDown,
    ArrowUp,
    ChevronDown,
    Copy,
    Desktop,
    Dismiss,
    Filter,
    Folder,
    Import,
    Key,
    Lock,
    Maximize,
    Minimize,
    Moon,
    More,
    Person,
    Question,
    Refresh,
    Restore,
    Save,
    Search,
    Settings,
    Star,
    StarFilled,
    Sun,
    Terminal,
    ThisPc,
    Undo,
    Warning,
}

/// <summary>
/// Outlines of the icons, on a 20 × 20 grid. Taken from Microsoft's Fluent UI System Icons (MIT licence,
/// github.com/microsoft/fluentui-system-icons, <c>@fluentui/svg-icons</c> 1.1.347, the <c>_20_regular</c> variants
/// unless named <c>filled</c>). Vector outlines instead of the Segoe Fluent Icons / Segoe MDL2 Assets fonts, which
/// Windows 8.1 / Server 2012 R2 do not have and which may not be shipped with the app. Licence: THIRD-PARTY-NOTICES.md.
/// SPEC NFR-07, ADR-0056
/// </summary>
public static class SymbolGeometry
{
    /// <summary>Size of the grid the outlines are drawn on.</summary>
    public const double GridSize = 20;

    private static readonly Dictionary<SymbolKind, string> Data = new()
    {
        [SymbolKind.Add] = "F1 M 10 2.5 c .28 0 .5 .22 .5 .5 v 6.5 H 17 a .5 .5 0 0 1 0 1 h -6.5 V 17 a .5 .5 0 0 1 -1 0 v -6.5 H 3 a .5 .5 0 0 1 0 -1 h 6.5 V 3 c 0 -.28 .22 -.5 .5 -.5", // add regular; was Segoe U+E710
        [SymbolKind.ArrowDown] = "F1 M 16.87 10.84 a .5 .5 0 1 0 -.74 -.68 l -5.63 6.17 V 2.5 a .5 .5 0 0 0 -1 0 v 13.83 l -5.63 -6.17 a .5 .5 0 0 0 -.74 .68 l 6.31 6.91 a .75 .75 0 0 0 1.11 0 z", // arrow_down regular; was Segoe U+E74B
        [SymbolKind.ArrowUp] = "F1 M 3.13 9.16 a .5 .5 0 1 0 .74 .68 L 9.5 3.67 V 17.5 a .5 .5 0 1 0 1 0 V 3.67 l 5.63 6.17 a .5 .5 0 0 0 .74 -.68 l -6.32 -6.92 a .75 .75 0 0 0 -1.1 0 z", // arrow_up regular; was Segoe U+E74A
        [SymbolKind.ChevronDown] = "F1 M 15.85 7.65 c .2 .2 .2 .5 0 .7 l -5.46 5.49 a .55 .55 0 0 1 -.78 0 L 4.15 8.35 a .5 .5 0 1 1 .7 -.7 L 10 12.8 l 5.15 -5.16 c .2 -.2 .5 -.2 .7 0", // chevron_down regular; was Segoe U+E70D
        [SymbolKind.Copy] = "F1 M 7 7 H 5 a 2 2 0 0 0 -2 2 v 6 c 0 1.1 .9 2 2 2 h 4 a 2 2 0 0 0 2 -2 h 1 a 3 3 0 0 1 -3 3 H 5 a 3 3 0 0 1 -3 -3 V 9 a 3 3 0 0 1 3 -3 h 2 z m 8 -5 a 3 3 0 0 1 3 3 v 6 a 3 3 0 0 1 -3 3 h -4 a 3 3 0 0 1 -3 -3 V 5 a 3 3 0 0 1 3 -3 z m -4 1 a 2 2 0 0 0 -2 2 v 6 c 0 1.1 .9 2 2 2 h 4 a 2 2 0 0 0 2 -2 V 5 a 2 2 0 0 0 -2 -2 z", // copy regular; was Segoe U+E8C8
        [SymbolKind.Desktop] = "F1 M 4 2 a 2 2 0 0 0 -2 2 v 9 c 0 1.1 .9 2 2 2 h 3 v 2 H 5.5 a .5 .5 0 0 0 0 1 h 9 a .5 .5 0 0 0 0 -1 H 13 v -2 h 3 a 2 2 0 0 0 2 -2 V 4 a 2 2 0 0 0 -2 -2 z m 8 13 v 2 H 8 v -2 z M 3 4 a 1 1 0 0 1 1 -1 h 12 a 1 1 0 0 1 1 1 v 9 a 1 1 0 0 1 -1 1 H 4 a 1 1 0 0 1 -1 -1 z", // desktop regular; was Segoe U+E7F4
        [SymbolKind.Dismiss] = "F1 m 4.09 4.22 .06 -.07 a .5 .5 0 0 1 .63 -.06 l .07 .06 L 10 9.29 l 5.15 -5.14 a .5 .5 0 0 1 .63 -.06 l .07 .06 c .18 .17 .2 .44 .06 .63 l -.06 .07 L 10.71 10 l 5.14 5.15 c .18 .17 .2 .44 .06 .63 l -.06 .07 a .5 .5 0 0 1 -.63 .06 l -.07 -.06 L 10 10.71 l -5.15 5.14 a .5 .5 0 0 1 -.63 .06 l -.07 -.06 a .5 .5 0 0 1 -.06 -.63 l .06 -.07 L 9.29 10 4.15 4.85 a .5 .5 0 0 1 -.06 -.63 l .06 -.07 z", // dismiss regular; was Segoe U+E711, E8BB
        [SymbolKind.Filter] = "F1 M 7.5 13 h 5 a .5 .5 0 0 1 .09 1 H 7.5 a .5 .5 0 0 1 -.09 -1 z h 5 z m -2 -4 h 9 a .5 .5 0 0 1 .09 1 H 5.5 a .5 .5 0 0 1 -.09 -1 z h 9 z m -2 -4 h 13 a .5 .5 0 0 1 .09 1 H 3.5 a .5 .5 0 0 1 -.09 -1 z h 13 z", // filter regular; was Segoe U+E71C
        [SymbolKind.Folder] = "F1 M 4.5 3 A 2.5 2.5 0 0 0 2 5.5 v 9 A 2.5 2.5 0 0 0 4.5 17 h 11 a 2.5 2.5 0 0 0 2.5 -2.5 v -7 A 2.5 2.5 0 0 0 15.5 5 H 9.7 L 8.23 3.51 A 1.8 1.8 0 0 0 6.98 3 z M 3 5.5 C 3 4.67 3.67 4 4.5 4 h 2.48 q .32 0 .53 .22 L 8.8 5.5 7.44 6.85 a .5 .5 0 0 1 -.35 .15 H 3 z M 3 8 h 4.09 c .4 0 .78 -.16 1.06 -.44 L 9.7 6 h 5.79 c .83 0 1.5 .67 1.5 1.5 v 7 c 0 .83 -.67 1.5 -1.5 1.5 h -11 A 1.5 1.5 0 0 1 3 14.5 z", // folder regular; was Segoe U+E8B7
        [SymbolKind.Import] = "F1 M 17.5 4 c .28 0 .5 .22 .5 .5 v 11 a .5 .5 0 0 1 -1 0 v -11 c 0 -.28 .22 -.5 .5 -.5 M 2 10 c 0 -.28 .22 -.5 .5 -.5 h 10.8 l -3.15 -3.15 a .5 .5 0 0 1 .7 -.7 l 4 4 A .5 .5 0 0 1 15 10 a .5 .5 0 0 1 -.15 .35 l -4 4 a .5 .5 0 0 1 -.7 -.7 l 3.14 -3.15 H 2.5 A .5 .5 0 0 1 2 10", // arrow_import regular; was Segoe U+E8B5
        [SymbolKind.Key] = "F1 M 15 6 a 1 1 0 1 1 -2 0 1 1 0 0 1 2 0 m -2.5 -4 a 5.45 5.45 0 0 0 -5.38 6.67 q .08 .42 -.14 .64 l -4.54 4.54 A 1.5 1.5 0 0 0 2 14.91 v 1.59 c 0 .83 .67 1.5 1.5 1.5 h 2 c .83 0 1.5 -.67 1.5 -1.5 V 16 h 1 a 1 1 0 0 0 1 -1 v -1 h 1 a 1 1 0 0 0 1 -1 v -.18 q .75 .19 1.5 .18 c 3.08 0 5.5 -2.42 5.5 -5.5 S 15.58 2 12.5 2 M 8 7.5 C 8 4.98 9.98 3 12.5 3 S 17 4.98 17 7.5 15.02 12 12.5 12 q -1 .01 -1.78 -.35 a .5 .5 0 0 0 -.72 .45 v .9 H 9 a 1 1 0 0 0 -1 1 v 1 H 7 a 1 1 0 0 0 -1 1 v .5 a .5 .5 0 0 1 -.5 .5 h -2 a .5 .5 0 0 1 -.5 -.5 v -1.59 a .5 .5 0 0 1 .15 -.35 l 4.54 -4.54 c .43 -.43 .52 -1.04 .4 -1.56 Q 8 8 8 7.5", // key regular; was Segoe U+E8D7
        [SymbolKind.Lock] = "F1 M 10 1 a 4 4 0 0 1 4 4 v 2.05 a 2.5 2.5 0 0 1 2 2.45 v 6 a 2.5 2.5 0 0 1 -2.5 2.5 h -7 A 2.5 2.5 0 0 1 4 15.5 v -6 c 0 -1.2 .86 -2.22 2 -2.45 V 5 a 4 4 0 0 1 4 -4 M 6.5 8 C 5.67 8 5 8.67 5 9.5 v 6 c 0 .83 .67 1.5 1.5 1.5 h 7 c .83 0 1.5 -.67 1.5 -1.5 v -6 c 0 -.83 -.67 -1.5 -1.5 -1.5 z m 3.5 3.5 a 1 1 0 1 1 0 2 1 1 0 0 1 0 -2 M 10 2 a 3 3 0 0 0 -3 3 v 2 h 6 V 5 a 3 3 0 0 0 -3 -3", // lock_closed regular; was Segoe U+E72E
        [SymbolKind.Maximize] = "F1 M 3 6 a 3 3 0 0 1 3 -3 h 8 a 3 3 0 0 1 3 3 v 8 a 3 3 0 0 1 -3 3 H 6 a 3 3 0 0 1 -3 -3 z m 3 -2 a 2 2 0 0 0 -2 2 v 8 c 0 1.1 .9 2 2 2 h 8 a 2 2 0 0 0 2 -2 V 6 a 2 2 0 0 0 -2 -2 z", // square regular; was Segoe U+E922
        [SymbolKind.Minimize] = "F1 M 3 10 c 0 -.28 .22 -.5 .5 -.5 h 13 a .5 .5 0 0 1 0 1 h -13 A .5 .5 0 0 1 3 10", // subtract regular; was Segoe U+E921, E738
        [SymbolKind.Moon] = "F1 M 15.5 13.5 A 6.98 6.98 0 0 1 4 14.39 c 2.83 -1.09 4.56 -2.42 5.6 -4.4 1.04 -2 1.33 -4.16 .75 -6.9 q 1.36 .17 2.58 .87 a 7 7 0 0 1 2.55 9.54 M 5.45 16.92 A 7.98 7.98 0 1 0 9.88 2.04 a .6 .6 0 0 0 -.61 .73 c .69 2.82 .43 4.88 -.55 6.76 -.94 1.78 -2.55 3.03 -5.55 4.1 a .6 .6 0 0 0 -.3 .9 8 8 0 0 0 2.59 2.39", // weather_moon regular; was Segoe U+E708
        [SymbolKind.More] = "F1 M 6.25 10 a 1.25 1.25 0 1 1 -2.5 0 1.25 1.25 0 0 1 2.5 0 m 5 0 a 1.25 1.25 0 1 1 -2.5 0 1.25 1.25 0 0 1 2.5 0 M 15 11.25 a 1.25 1.25 0 1 0 0 -2.5 1.25 1.25 0 0 0 0 2.5", // more_horizontal regular; was Segoe U+E712
        [SymbolKind.Person] = "F1 M 10 2 a 4 4 0 1 0 0 8 4 4 0 0 0 0 -8 M 7 6 a 3 3 0 1 1 6 0 3 3 0 0 1 -6 0 m -2 5 a 2 2 0 0 0 -2 2 c 0 1.7 .83 2.97 2.13 3.8 A 9 9 0 0 0 10 18 c 1.85 0 3.58 -.39 4.87 -1.2 A 4.4 4.4 0 0 0 17 13 a 2 2 0 0 0 -2 -2 z m -1 2 a 1 1 0 0 1 1 -1 h 10 a 1 1 0 0 1 1 1 c 0 1.3 -.62 2.28 -1.67 2.95 A 8 8 0 0 1 10 17 a 8 8 0 0 1 -4.33 -1.05 A 3.4 3.4 0 0 1 4 13", // person regular; was Segoe U+E77B
        [SymbolKind.Question] = "F1 M 10 2 a 8 8 0 1 1 0 16 8 8 0 0 1 0 -16 m 0 1 a 7 7 0 1 0 0 14 7 7 0 0 0 0 -14 m 0 10.5 a .75 .75 0 1 1 0 1.5 .75 .75 0 0 1 0 -1.5 m 0 -8 a 2.5 2.5 0 0 1 1.65 4.38 l -.15 .12 -.22 .17 -.09 .07 -.16 .15 c -.33 .36 -.53 .85 -.53 1.61 a .5 .5 0 0 1 -1 0 3.2 3.2 0 0 1 1.16 -2.62 l .25 -.19 .12 -.1 A 1.5 1.5 0 0 0 10 6.5 c -.83 0 -1.5 .67 -1.5 1.5 a .5 .5 0 0 1 -1 0 A 2.5 2.5 0 0 1 10 5.5", // question_circle regular; was Segoe U+E9CE
        [SymbolKind.Refresh] = "F1 M 11.41 3.64 a .5 .5 0 0 0 0 -.71 L 9.3 .8 a .5 .5 0 0 0 -.7 .7 l 1 1 a 7.5 7.5 0 0 0 -4.08 13.5 .5 .5 0 0 0 .6 -.8 A 6.5 6.5 0 0 1 10.14 3.5 L 8.59 5.04 a .5 .5 0 0 0 .7 .7 z M 8.6 16.36 a .5 .5 0 0 0 0 .71 l 2.12 2.12 a .5 .5 0 0 0 .7 -.7 l -1 -1 a 7.5 7.5 0 0 0 4.07 -13.5 .5 .5 0 1 0 -.59 .8 q .37 .28 .7 .61 a 6.5 6.5 0 0 1 -4.73 11.1 l 1.55 -1.55 a .5 .5 0 1 0 -.7 -.7 z", // arrow_sync regular; was Segoe U+E72C
        [SymbolKind.Restore] = "F1 M 6.09 4 H 5.05 A 2.5 2.5 0 0 1 7.5 2 H 14 a 4 4 0 0 1 4 4 v 6.5 a 2.5 2.5 0 0 1 -2 2.45 v -1.04 c .58 -.2 1 -.76 1 -1.41 V 6 a 3 3 0 0 0 -3 -3 H 7.5 c -.65 0 -1.2 .42 -1.41 1 M 4.5 5 A 2.5 2.5 0 0 0 2 7.5 v 8 A 2.5 2.5 0 0 0 4.5 18 h 8 a 2.5 2.5 0 0 0 2.5 -2.5 v -8 A 2.5 2.5 0 0 0 12.5 5 z M 3 7.5 C 3 6.67 3.67 6 4.5 6 h 8 c .83 0 1.5 .67 1.5 1.5 v 8 c 0 .83 -.67 1.5 -1.5 1.5 h -8 A 1.5 1.5 0 0 1 3 15.5 z", // square_multiple regular; was Segoe U+E923
        [SymbolKind.Save] = "F1 M 3 5 c 0 -1.1 .9 -2 2 -2 h 8.38 a 2 2 0 0 1 1.41 .59 l 1.62 1.62 A 2 2 0 0 1 17 6.62 V 15 a 2 2 0 0 1 -2 2 H 5 a 2 2 0 0 1 -2 -2 z m 2 -1 a 1 1 0 0 0 -1 1 v 10 a 1 1 0 0 0 1 1 v -4.5 c 0 -.83 .67 -1.5 1.5 -1.5 h 7 c .83 0 1.5 .67 1.5 1.5 V 16 a 1 1 0 0 0 1 -1 V 6.62 a 1 1 0 0 0 -.3 -.7 L 14.1 4.28 a 1 1 0 0 0 -.71 -.29 H 13 v 2.5 c 0 .83 -.67 1.5 -1.5 1.5 h -4 A 1.5 1.5 0 0 1 6 6.5 V 4 z m 2 0 v 2.5 c 0 .28 .22 .5 .5 .5 h 4 a .5 .5 0 0 0 .5 -.5 V 4 z m 7 12 v -4.5 a .5 .5 0 0 0 -.5 -.5 h -7 a .5 .5 0 0 0 -.5 .5 V 16 z", // save regular; was Segoe U+E74E
        [SymbolKind.Search] = "F1 M 13.73 14.44 a 6.5 6.5 0 1 1 .7 -.7 l 3.42 3.4 a .5 .5 0 0 1 -.63 .77 l -.07 -.06 z m -.71 -.71 A 5.5 5.5 0 0 0 15 9.5 a 5.5 5.5 0 1 0 -1.98 4.23", // search regular; was Segoe U+E721
        [SymbolKind.Settings] = "F1 M 1.91 7.38 A 8.5 8.5 0 0 1 3.7 4.3 a .5 .5 0 0 1 .54 -.13 l 1.92 .68 a 1 1 0 0 0 1.32 -.76 l .36 -2 a .5 .5 0 0 1 .4 -.4 9 9 0 0 1 3.55 0 q .32 .08 .38 .4 l .37 2 a 1 1 0 0 0 1.32 .76 l 1.92 -.68 a .5 .5 0 0 1 .54 .13 8.5 8.5 0 0 1 1.78 3.08 q .08 .31 -.15 .54 l -1.56 1.32 a 1 1 0 0 0 0 1.52 l 1.56 1.32 a .5 .5 0 0 1 .15 .54 8.5 8.5 0 0 1 -1.78 3.08 .5 .5 0 0 1 -.54 .13 l -1.92 -.68 a 1 1 0 0 0 -1.32 .76 l -.37 2 a .5 .5 0 0 1 -.38 .4 8.5 8.5 0 0 1 -3.56 0 .5 .5 0 0 1 -.39 -.4 l -.36 -2 a 1 1 0 0 0 -1.32 -.76 l -1.92 .68 a .5 .5 0 0 1 -.54 -.13 8.5 8.5 0 0 1 -1.78 -3.08 .5 .5 0 0 1 .15 -.54 l 1.56 -1.32 a 1 1 0 0 0 0 -1.52 L 2.06 7.92 a .5 .5 0 0 1 -.15 -.54 m 1.06 0 1.3 1.1 a 2 2 0 0 1 0 3.04 l -1.3 1.1 q .45 1.19 1.25 2.16 l 1.6 -.58 a 2 2 0 0 1 2.63 1.53 l .3 1.67 a 8 8 0 0 0 2.5 0 l .3 -1.67 a 2 2 0 0 1 2.64 -1.53 l 1.6 .58 a 8 8 0 0 0 1.24 -2.16 l -1.3 -1.1 a 2 2 0 0 1 0 -3.04 l 1.3 -1.1 a 8 8 0 0 0 -1.25 -2.16 l -1.6 .58 a 2 2 0 0 1 -2.63 -1.53 l -.3 -1.67 a 8 8 0 0 0 -2.5 0 l -.3 1.67 A 2 2 0 0 1 5.81 5.8 l -1.6 -.58 a 8 8 0 0 0 -1.24 2.16 M 7.5 10 a 2.5 2.5 0 1 1 5 0 2.5 2.5 0 0 1 -5 0 m 1 0 a 1.5 1.5 0 1 0 3 0 1.5 1.5 0 0 0 -3 0", // settings regular; was Segoe U+E713
        [SymbolKind.Star] = "F1 M 9.1 2.9 a 1 1 0 0 1 1.8 0 l 1.93 3.91 4.31 .63 a 1 1 0 0 1 .56 1.7 l -3.12 3.05 .73 4.3 a 1 1 0 0 1 -1.45 1.05 L 10 15.51 l -3.86 2.03 a 1 1 0 0 1 -1.45 -1.05 l .74 -4.3 L 2.3 9.14 a 1 1 0 0 1 .56 -1.7 l 4.31 -.63 z m .9 .44 L 8.07 7.25 a 1 1 0 0 1 -.75 .55 L 3 8.43 l 3.12 3.04 a 1 1 0 0 1 .3 .89 l -.75 4.3 3.87 -2.03 a 1 1 0 0 1 .93 0 l 3.86 2.03 -.74 -4.3 a 1 1 0 0 1 .29 -.89 L 17 8.43 l -4.32 -.63 a 1 1 0 0 1 -.75 -.55 z", // star regular; was Segoe U+E734
        [SymbolKind.StarFilled] = "F1 M 9.1 2.9 a 1 1 0 0 1 1.8 0 l 1.93 3.91 4.31 .63 a 1 1 0 0 1 .56 1.7 l -3.12 3.05 .73 4.3 a 1 1 0 0 1 -1.45 1.05 L 10 15.51 l -3.86 2.03 a 1 1 0 0 1 -1.45 -1.05 l .74 -4.3 L 2.3 9.14 a 1 1 0 0 1 .56 -1.7 l 4.31 -.63 z", // star filled; was Segoe U+E735
        [SymbolKind.Sun] = "F1 M 10 2 c .28 0 .5 .22 .5 .5 v 1 a .5 .5 0 0 1 -1 0 v -1 c 0 -.28 .22 -.5 .5 -.5 m 0 12 a 4 4 0 1 0 0 -8 4 4 0 0 0 0 8 m 0 -1 a 3 3 0 1 1 0 -6 3 3 0 0 1 0 6 m 7.5 -2.5 a .5 .5 0 0 0 0 -1 h -1 a .5 .5 0 0 0 0 1 z M 10 16 c .28 0 .5 .22 .5 .5 v 1 a .5 .5 0 0 1 -1 0 v -1 c 0 -.28 .22 -.5 .5 -.5 m -6.5 -5.5 a .5 .5 0 0 0 0 -1 H 2.46 a .5 .5 0 0 0 0 1 z m .65 -6.35 c .2 -.2 .5 -.2 .7 0 l 1 1 a .5 .5 0 1 1 -.7 .7 l -1 -1 a .5 .5 0 0 1 0 -.7 m .7 11.7 a .5 .5 0 0 1 -.7 -.7 l 1 -1 a .5 .5 0 0 1 .7 .7 z m 11 -11.7 a .5 .5 0 0 0 -.7 0 l -1 1 a .5 .5 0 0 0 .7 .7 l 1 -1 a .5 .5 0 0 0 0 -.7 m -.7 11.7 a .5 .5 0 0 0 .7 -.7 l -1 -1 a .5 .5 0 0 0 -.7 .7 z", // weather_sunny regular; was Segoe U+E706
        [SymbolKind.Terminal] = "F1 M 4.5 3 H 15.5 A 2.5 2.5 0 0 1 18 5.5 V 14.5 A 2.5 2.5 0 0 1 15.5 17 H 4.5 A 2.5 2.5 0 0 1 2 14.5 V 5.5 A 2.5 2.5 0 0 1 4.5 3 Z M 4.5 4 A 1.5 1.5 0 0 0 3 5.5 V 14.5 A 1.5 1.5 0 0 0 4.5 16 H 15.5 A 1.5 1.5 0 0 0 17 14.5 V 5.5 A 1.5 1.5 0 0 0 15.5 4 Z M 5.65 7.15 A .5 .5 0 0 1 6.35 7.15 L 9.35 10.15 A .5 .5 0 0 1 9.35 10.85 L 6.35 13.85 A .5 .5 0 0 1 5.65 13.15 L 8.29 10.5 L 5.65 7.85 A .5 .5 0 0 1 5.65 7.15 Z M 10.5 12.5 H 14 V 13.5 H 10.5 Z", // hand-drawn terminal outline (rounded window, > prompt, cursor); Fluent window_console path not at hand
        [SymbolKind.ThisPc] = "F1 M 4 2 a 2 2 0 0 0 -2 2 v 12 c 0 1.1 .9 2 2 2 h 2.09 a 1.5 1.5 0 0 1 0 -1 H 4 a 1 1 0 0 1 -1 -1 V 4 a 1 1 0 0 1 1 -1 h 4 a 1 1 0 0 1 1 1 h 1 a 2 2 0 0 0 -2 -2 z m 1 5 c 0 -1.1 .9 -2 2 -2 h 9 a 2 2 0 0 1 2 2 v 6 a 2 2 0 0 1 -2 2 h -2 v 2 h 1.5 a .5 .5 0 0 1 0 1 h -8 a .5 .5 0 0 1 0 -1 H 9 v -2 H 7 a 2 2 0 0 1 -2 -2 z m 5 10 h 3 v -2 h -3 z m 6 -3 a 1 1 0 0 0 1 -1 V 7 a 1 1 0 0 0 -1 -1 H 7 a 1 1 0 0 0 -1 1 v 6 a 1 1 0 0 0 1 1 z", // desktop_tower regular; was Segoe U+E977
        [SymbolKind.Undo] = "F1 M 5 2.5 a .5 .5 0 0 0 -1 0 v 4.9 c 0 .33 .27 .6 .6 .6 h 4.9 a .5 .5 0 0 0 0 -1 H 5.9 l 3.48 -3.02 a 4 4 0 0 1 5.25 6.04 l -8.17 7.1 a .5 .5 0 0 0 .65 .76 l 8.17 -7.1 a 5 5 0 0 0 -6.56 -7.55 L 5 6.46 z", // arrow_undo regular; was Segoe U+E7A7
        [SymbolKind.Warning] = "F1 M 7.37 3.56 a 3 3 0 0 1 5.26 0 l 5.5 10 A 3 3 0 0 1 15.5 18 h -11 a 3 3 0 0 1 -2.63 -4.44 z m 4.38 .48 a 2 2 0 0 0 -3.5 0 l -5.5 10 A 2 2 0 0 0 4.5 17 h 11 a 2 2 0 0 0 1.75 -2.96 z M 10 12.75 a .75 .75 0 1 1 0 1.5 .75 .75 0 0 1 0 -1.5 m 0 -6.25 c .28 0 .5 .22 .5 .5 v 4 a .5 .5 0 0 1 -1 0 V 7 c 0 -.28 .22 -.5 .5 -.5", // warning regular; was Segoe U+E7BA
    };

    private static readonly Dictionary<SymbolKind, Geometry> Cache = [];

    /// <summary>All icon kinds that have an outline.</summary>
    public static IEnumerable<SymbolKind> Kinds => Data.Keys;

    /// <summary>The frozen outline of <paramref name="kind"/>, parsed once and shared by every icon.</summary>
    public static Geometry Get(SymbolKind kind)
    {
        if (Cache.TryGetValue(kind, out var geometry)) return geometry;
        geometry = Geometry.Parse(Data[kind]);
        geometry.Freeze();
        Cache[kind] = geometry;
        return geometry;
    }
}
