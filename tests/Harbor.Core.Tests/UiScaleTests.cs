using Harbor.Core.Model;

namespace Harbor.Core.Tests;

// SPEC FR-77, ADR-0058
public class UiScaleTests
{
    [Theory]
    [InlineData(1.0, 1.0)]
    [InlineData(1.25, 1.25)]
    [InlineData(1.2, 1.25)]
    [InlineData(0.5, 1.0)]
    [InlineData(3.0, 1.5)]
    [InlineData(double.NaN, 1.0)]
    [InlineData(double.PositiveInfinity, 1.0)]
    public void A_stored_scale_is_read_as_the_nearest_level(double stored, double expected) =>
        Assert.Equal(expected, UiScale.Normalize(stored));

    [Fact]
    public void Labels_are_percentages_with_the_default_marked()
    {
        Assert.Equal(new[] { "100% (default)", "110%", "125%", "150%" }, UiScale.Levels.Select(UiScale.Label));
    }

    [Fact]
    public void A_window_grows_with_the_scale_but_not_beyond_the_screen()
    {
        Assert.Equal(1000, UiScale.Fit(800, 1.25, 1920));
        Assert.Equal(900, UiScale.Fit(800, 1.25, 900));
        Assert.Equal(700, UiScale.Fit(800, 1.25, 700)); // the designed size is already too large: the screen wins
        Assert.Equal(800, UiScale.Fit(800, 1.0, 1920));
    }

    [Fact]
    public void Defaults_to_100_percent()
    {
        Assert.Equal(1.0, new HarborSettings().UiScale);
    }

    [Fact]
    public void Settings_offer_one_option_per_level_and_find_the_stored_one()
    {
        Assert.Equal(UiScale.Levels, UiScaleOption.All.Select(o => o.Scale));
        Assert.Same(UiScaleOption.All[2], UiScaleOption.Of(1.2));
        Assert.Equal("125%", UiScaleOption.Of(1.25).ToString());
    }
}
