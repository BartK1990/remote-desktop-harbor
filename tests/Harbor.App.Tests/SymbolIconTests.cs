using System.IO;
using System.Text.RegularExpressions;
using Harbor.App.Controls;

namespace Harbor.App.Tests;

/// <summary>SPEC NFR-07, ADR-0056: icons are vector outlines, so they show on Windows versions without the Segoe icon fonts.</summary>
public class SymbolIconTests
{
    [Fact]
    public void Every_icon_kind_has_an_outline_on_the_20_px_grid()
    {
        Assert.Equal(Enum.GetValues<SymbolKind>().Order(), SymbolGeometry.Kinds.Order());
        Assert.All(Enum.GetValues<SymbolKind>(), kind =>
        {
            var bounds = SymbolGeometry.Get(kind).Bounds;
            Assert.False(bounds.IsEmpty, kind.ToString());
            Assert.InRange(bounds.Left, 0, SymbolGeometry.GridSize);
            Assert.InRange(bounds.Right, 0, SymbolGeometry.GridSize);
            Assert.InRange(bounds.Top, 0, SymbolGeometry.GridSize);
            Assert.InRange(bounds.Bottom, 0, SymbolGeometry.GridSize);
        });
    }

    [Fact]
    public void Outlines_are_parsed_once_and_frozen()
    {
        var geometry = SymbolGeometry.Get(SymbolKind.Copy);
        Assert.True(geometry.IsFrozen);
        Assert.Same(geometry, SymbolGeometry.Get(SymbolKind.Copy));
    }

    [Fact]
    public void No_view_draws_icons_with_an_icon_font()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Xaml");
        var glyph = new Regex(@"&#x[Ee][0-9A-Fa-f]{3};|[-]");
        Assert.All(Directory.EnumerateFiles(dir, "*.xaml", SearchOption.AllDirectories), file =>
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("Segoe Fluent Icons", text);
            Assert.DoesNotContain("Segoe MDL2 Assets", text);
            Assert.False(glyph.IsMatch(text), Path.GetFileName(file));
        });
    }
}
