using Koy.Core.Animation;

namespace Koy.Core.Tests.Animation;

public class PixelSnapTests
{
    [Theory]
    [InlineData(3.3, 1.0, 3.0)]
    [InlineData(3.5, 1.0, 4.0)]
    [InlineData(-3.5, 1.0, -4.0)]
    [InlineData(1.0, 1.25, 0.8)]   // 1,25 px → 1 px
    [InlineData(5.0, 1.25, 4.8)]   // 6,25 px → 6 px
    [InlineData(5.0, 1.5, 5.333)]  // 7,5 px → 8 px
    public void Rounds_to_whole_device_pixels(double dip, double scale, double expected)
    {
        var snapped = PixelSnap.Round(dip, scale);
        var px = snapped * scale;
        Assert.Equal(Math.Round(px), px, 9);
        Assert.Equal(expected, snapped, 1);
    }

    [Fact]
    public void Invalid_scale_leaves_value()
    {
        Assert.Equal(2.37, PixelSnap.Round(2.37, 0));
        Assert.Equal(double.NaN, PixelSnap.Round(double.NaN, 1.5));
    }
}
