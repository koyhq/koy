using Koy.Core.Dock;
using Koy.Core.Shell;
using Koy.Core.Visibility;
using Xunit;

namespace Koy.Core.Tests;

public class EdgePollPolicyTests
{
    private static readonly WindowRect Screen = new(0, 0, 1920, 1080);

    [Theory]
    [InlineData(DockEdge.Top, 500, 0, 0)]
    [InlineData(DockEdge.Top, 500, 300, 300)]
    [InlineData(DockEdge.Bottom, 500, 1079, 0)]
    [InlineData(DockEdge.Bottom, 500, 1000, 79)]
    [InlineData(DockEdge.Left, 10, 500, 10)]
    [InlineData(DockEdge.Right, 1919, 500, 0)]
    public void Distance_is_measured_to_the_trigger_edge(DockEdge edge, int x, int y, int expected)
    {
        Assert.Equal(expected, EdgePollPolicy.DistanceToEdge(edge, x, y, Screen));
    }

    [Fact]
    public void Cursor_on_another_monitor_is_infinitely_far()
    {
        Assert.Equal(int.MaxValue, EdgePollPolicy.DistanceToEdge(DockEdge.Top, 2500, 0, Screen));
    }

    [Fact]
    public void Near_the_edge_polls_fast_far_away_polls_slowly()
    {
        Assert.Equal(EdgePollPolicy.Near, EdgePollPolicy.IntervalFor(0, 1.0));
        Assert.Equal(EdgePollPolicy.Near, EdgePollPolicy.IntervalFor(160, 1.0));
        Assert.Equal(EdgePollPolicy.Far, EdgePollPolicy.IntervalFor(161, 1.0));
        Assert.Equal(EdgePollPolicy.Far, EdgePollPolicy.IntervalFor(int.MaxValue, 1.0));
    }

    [Fact]
    public void Near_band_scales_with_dpi()
    {
        Assert.Equal(EdgePollPolicy.Near, EdgePollPolicy.IntervalFor(300, 2.0));
        Assert.Equal(EdgePollPolicy.Far, EdgePollPolicy.IntervalFor(330, 2.0));
    }
}
