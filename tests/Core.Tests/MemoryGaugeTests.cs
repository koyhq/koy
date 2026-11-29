using System.Globalization;
using Koy.Core.Diagnostics;

namespace Koy.Core.Tests;

public class MemoryGaugeTests
{
    private static readonly CultureInfo Tr = new("tr-TR");

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    [InlineData(-5L)]
    public void Unmeasured_memory_shows_a_dash_not_a_made_up_value(long? bytes)
    {
        var g = MemoryGauge.For(bytes, Tr);
        Assert.Equal(new MemoryGaugeValue(0, "–", 0, 0), g);
    }

    [Theory]
    [InlineData(52, 0)]
    [InlineData(150, 0)]
    [InlineData(151, 1)]
    [InlineData(200, 1)]
    [InlineData(201, 2)]
    public void Level_follows_the_150_mb_target_and_200_mb_limit(int mb, int level) =>
        Assert.Equal(level, MemoryGauge.For(mb * 1024L * 1024, Tr).Level);

    [Fact]
    public void Text_and_percent()
    {
        var g = MemoryGauge.For(52L * 1024 * 1024 + 300 * 1024, Tr);
        Assert.Equal(52.3, g.Mb);
        Assert.Equal("52,3 MB / 150 MB", g.Text);
        Assert.Equal(52.3 / 150 * 100, g.Percent, 6);
        Assert.Equal(100, MemoryGauge.For(400L * 1024 * 1024, Tr).Percent);
    }
}
