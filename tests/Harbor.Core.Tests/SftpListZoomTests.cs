using Harbor.Core.Model;

namespace Harbor.Core.Tests;

// SPEC FR-84
public class SftpListZoomTests
{
    [Fact]
    public void Steps_by_ten_percent_between_70_and_150()
    {
        Assert.Equal(1.1, SftpListZoom.In(1.0));
        Assert.Equal(0.9, SftpListZoom.Out(1.0));
        Assert.Equal(1.5, SftpListZoom.In(1.5));
        Assert.Equal(0.7, SftpListZoom.Out(0.7));
    }

    [Fact]
    public void Repeated_steps_land_on_whole_levels()
    {
        var zoom = SftpListZoom.Default;
        for (var i = 0; i < 3; i++) zoom = SftpListZoom.Out(zoom);
        Assert.Equal(0.7, zoom);
        Assert.Equal("70%", SftpListZoom.Label(zoom));
        for (var i = 0; i < 3; i++) zoom = SftpListZoom.In(zoom);
        Assert.True(SftpListZoom.IsDefault(zoom));
    }

    [Theory]
    [InlineData(0.1, 0.7)]
    [InlineData(5.0, 1.5)]
    [InlineData(1.24, 1.2)]
    [InlineData(double.NaN, 1.0)]
    [InlineData(double.NegativeInfinity, 1.0)]
    public void Stored_values_are_read_as_a_valid_level(double stored, double expected) =>
        Assert.Equal(expected, SftpListZoom.Normalize(stored));

    [Fact]
    public void Defaults_to_100_percent() => Assert.Equal("100%", SftpListZoom.Label(new HarborSettings().SftpListZoom));
}
