using Koy.Core.Display;
using Koy.Core.Dock;
using Koy.Core.Settings;
using Koy.Core.Shell;

namespace Koy.Core.Tests.Dock;

public class DockGraphiteTests
{
    [Fact]
    public void On_by_default_and_tiles_default_to_d2()
    {
        var d = new DockSettings();
        Assert.True(d.GraphiteDesign);
        Assert.True(d.GraphiteTiles);
        Assert.True(DockGraphite.Applies(d));
        Assert.False(DockGraphite.Applies(d with { GraphiteDesign = false }));
    }

    [Theory]
    [InlineData(DockStyleMode.FloatingCapsule, DockEdge.Bottom, true)]
    [InlineData(DockStyleMode.FloatingCapsule, DockEdge.Left, true)]
    [InlineData(DockStyleMode.FullWidth, DockEdge.Bottom, true)]
    [InlineData(DockStyleMode.FullWidth, DockEdge.Top, true)]
    [InlineData(DockStyleMode.FullWidth, DockEdge.Left, false)]   // dikey tam genişliğin Grafit tasarımı yok
    [InlineData(DockStyleMode.FullWidth, DockEdge.Right, false)]
    public void Applies_with_the_flag_except_vertical_full_width(DockStyleMode style, DockEdge edge, bool applies)
    {
        var d = new DockSettings { GraphiteDesign = true, Style = style, Edge = edge };
        Assert.Equal(applies, DockGraphite.Applies(d));
    }

    [Fact]
    public void Full_width_is_44_with_graphite_and_48_without()
    {
        Assert.Equal(48, DockGraphite.FullWidthHeight(new DockSettings { Style = DockStyleMode.FullWidth, GraphiteDesign = false }));
        Assert.Equal(44, DockGraphite.FullWidthHeight(new DockSettings { Style = DockStyleMode.FullWidth, GraphiteDesign = true }));
        // Dikey tam genişlik bugünkü çubukla kalır.
        Assert.Equal(48, DockGraphite.FullWidthHeight(new DockSettings { Style = DockStyleMode.FullWidth, GraphiteDesign = true, Edge = DockEdge.Left }));
    }

    [Fact]
    public void Resolver_reserves_the_graphite_bar_height()
    {
        var monitor = new DisplayMonitor("m", "M", new WindowRect(0, 0, 1920, 1080), new WindowRect(0, 0, 1920, 1080), true);
        var classic = DockPositionResolver.Resolve(monitor, DockStyleMode.FullWidth, DockProximityMode.ReserveSpace, 0, default);
        var graphite = DockPositionResolver.Resolve(monitor, DockStyleMode.FullWidth, DockProximityMode.ReserveSpace, 0, default,
            fullWidthHeightDip: DockGraphite.FullWidthHeightDip);

        Assert.Equal(48, classic.HeightDip);
        Assert.Equal(48, classic.AppBarReservedHeightDip);
        Assert.Equal(44, graphite.HeightDip);
        Assert.Equal(44, graphite.AppBarReservedHeightDip);
        Assert.Equal(1080 - 44, graphite.TopDip);
    }

    [Fact]
    public void Graphite_island_snaps_in_reserve_space_without_shrinking()
    {
        // "Yer ayır"da ada kenara yapışır (büyütülmüş pencereyle arada boşluk yok) ama 60 DIP kalır; bugünkü kapsül 46'ya incelir.
        var monitor = new DisplayMonitor("m", "M", new WindowRect(0, 0, 1920, 1080), new WindowRect(0, 0, 1920, 1080), true);
        var classicDock = new DockSettings { GraphiteDesign = false };
        var graphiteDock = new DockSettings { GraphiteDesign = true };
        var classic = DockPositionResolver.Resolve(monitor, classicDock.Style, classicDock.Proximity, 600, default,
            snappedHeightDip: DockGraphite.SnappedHeight(classicDock));
        var graphite = DockPositionResolver.Resolve(monitor, graphiteDock.Style, graphiteDock.Proximity, 600, default,
            fullWidthHeightDip: DockGraphite.FullWidthHeight(graphiteDock), snappedHeightDip: DockGraphite.SnappedHeight(graphiteDock));

        Assert.Equal(DockProximityMode.ReserveSpace, graphiteDock.Proximity);
        Assert.True(classic.IsSnapped);
        Assert.Equal(46, classic.HeightDip);
        Assert.Equal(46, classic.AppBarReservedHeightDip);

        Assert.True(graphite.IsSnapped);
        Assert.Equal(60, graphite.HeightDip);
        Assert.Equal(1080 - 60, graphite.TopDip);
        Assert.Equal(60, graphite.AppBarReservedHeightDip);
        Assert.Equal(0, graphite.CornerRadiusBottomLeft);
        Assert.Equal(0, graphite.CornerRadiusBottomRight);

        // Tam genişlikte yapışık kalınlık kullanılmaz.
        Assert.Equal(46, DockGraphite.SnappedHeight(graphiteDock with { Style = DockStyleMode.FullWidth }));
    }

    [Fact]
    public void Hidden_snapped_graphite_island_slides_fully_off_the_edge()
    {
        var monitor = new DisplayMonitor("m", "M", new WindowRect(0, 0, 1920, 1080), new WindowRect(0, 0, 1920, 1080), true);
        var resolved = DockPositionResolver.Resolve(monitor, DockStyleMode.FloatingCapsule, DockProximityMode.ReserveSpace, 600, default,
            snappedHeightDip: DockPositionResolver.FloatingHeightDip);
        var decision = DockPresentationPolicy.Decide(new DockPresentationInput(
            resolved, DockEdge.Bottom, DockProximityMode.ReserveSpace, HideInFullscreen: true, HiddenEdgeLineEnabled: false, EdgeOffsetDip: 0,
            IsForegroundFullscreen: true, IsMouseAtEdge: false, ControllerVisible: null, SnappedHeightDip: DockPositionResolver.FloatingHeightDip));

        Assert.False(decision.ShouldShow);
        // 60 DIP ada + 10 DIP pay: bugünkü 46 ile kaysaydı 14 DIP görünür kalırdı.
        Assert.Equal(60 + 10, decision.TargetY);
    }

    [Theory]
    [InlineData(DockEdge.Bottom, 0, -1)]
    [InlineData(DockEdge.Top, 0, 1)]
    [InlineData(DockEdge.Left, 1, 0)]
    [InlineData(DockEdge.Right, -1, 0)]
    public void Lift_points_towards_the_screen_centre(DockEdge edge, double x, double y)
    {
        Assert.Equal((x, y), DockGraphite.LiftDirection(edge));
    }

    [Fact]
    public void Bounce_peaks_once_and_lands_without_overshoot()
    {
        Assert.Equal(0, DockGraphite.BounceHeight(0));
        Assert.Equal(0, DockGraphite.BounceHeight(DockGraphite.BounceSeconds));
        Assert.Equal(0, DockGraphite.BounceHeight(-1));
        Assert.Equal(DockGraphite.BouncePeakDip, DockGraphite.BounceHeight(DockGraphite.BounceSeconds * DockGraphite.BouncePeakAt), 3);

        // Tek tepe: tepeye kadar artar, sonra azalır; hiçbir an 0'ın altına (yere gömülme) ya da tepenin üstüne çıkmaz.
        var previous = 0.0;
        var peaked = false;
        for (var ms = 1; ms < 540; ms++)
        {
            var h = DockGraphite.BounceHeight(ms / 1000.0);
            Assert.InRange(h, 0, DockGraphite.BouncePeakDip + 1e-6);
            if (!peaked && h < previous)
                peaked = true;
            if (peaked)
                Assert.True(h <= previous + 1e-9, $"{ms} ms'de ikinci yükselme");
            previous = h;
        }

        Assert.True(peaked);
    }

    [Fact]
    public void Bounce_only_for_closed_apps_and_never_with_reduced_motion()
    {
        Assert.True(DockGraphite.ShouldBounce(isRunning: false, reduceMotion: false));
        Assert.False(DockGraphite.ShouldBounce(isRunning: true, reduceMotion: false));
        Assert.False(DockGraphite.ShouldBounce(isRunning: false, reduceMotion: true));
    }

    [Theory]
    [InlineData(false, false, 5, 0)]
    [InlineData(true, false, 5, 1)]
    [InlineData(true, true, 16, 1)]
    public void Indicator_is_a_dot_when_running_and_a_line_when_active(bool running, bool active, double width, double opacity)
    {
        Assert.Equal(width, DockGraphite.IndicatorWidth(running, active));
        Assert.Equal(opacity, DockGraphite.IndicatorOpacity(running));
    }

    [Fact]
    public void Label_waits_then_fades_in_and_rises_into_place()
    {
        Assert.Equal((0.0, DockGraphite.LabelRiseDip), DockGraphite.Label(0));
        Assert.Equal((0.0, DockGraphite.LabelRiseDip), DockGraphite.Label(0.05));

        var (midOpacity, midRise) = DockGraphite.Label(0.06 + 0.06);
        Assert.Equal(0.5, midOpacity, 3);
        Assert.InRange(midRise, 0, DockGraphite.LabelRiseDip);

        var (opacity, rise) = DockGraphite.Label(0.5);
        Assert.Equal(1, opacity);
        Assert.Equal(0, rise, 6);
        Assert.False(DockGraphite.LabelSettled(0.2));
        Assert.True(DockGraphite.LabelSettled(0.29));
    }

    [Fact]
    public void Springs_settle_close_to_the_design_durations()
    {
        // Kritik sönüm: (1 + ωt)·e^(−ωt) = 0,05 eşiğine yükselme ~260 ms, gösterge ~380 ms'de ulaşır.
        static double Settle(double k)
        {
            var w = Math.Sqrt(k);
            for (var t = 0.0; t < 2; t += 0.001)
                if ((1 + w * t) * Math.Exp(-w * t) <= 0.05)
                    return t;
            return 2;
        }

        Assert.InRange(Settle(DockGraphite.LiftStiffness), 0.24, 0.28);
        Assert.InRange(Settle(DockGraphite.IndicatorStiffness), 0.36, 0.40);
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(1.0, 1.0)]
    [InlineData(0.5, 0.5)]   // doğrusal eğri (0,0,1,1)
    public void Linear_bezier_is_identity(double x, double y)
    {
        Assert.Equal(y, CubicBezier.Ease(0, 0, 1, 1, x), 5);
    }

    [Fact]
    public void Ease_out_bezier_is_ahead_of_linear_and_monotonic()
    {
        var previous = 0.0;
        for (var i = 1; i < 100; i++)
        {
            var x = i / 100.0;
            var y = CubicBezier.Ease(0.22, 1, 0.36, 1, x);
            Assert.True(y >= x, $"x={x}");
            Assert.True(y >= previous);
            previous = y;
        }
    }

    [Fact]
    public void Graphite_settings_are_valid_in_both_styles_and_toggling_the_flag_rebuilds_and_reserves_again()
    {
        Assert.Equal(DockSettingScope.Both, DockSettingsMatrix.ScopeOf(nameof(DockSettings.GraphiteDesign)));
        Assert.Equal(DockSettingScope.Both, DockSettingsMatrix.ScopeOf(nameof(DockSettings.GraphiteTiles)));

        var before = new AppSettings();
        var flag = DockSettingsDiff.Compare(before, before with { Dock = before.Dock with { GraphiteDesign = !before.Dock.GraphiteDesign } });
        Assert.True(flag.RebuildViewModels);
        Assert.True(flag.ReconcileAppBar);

        var tiles = DockSettingsDiff.Compare(before, before with { Dock = before.Dock with { GraphiteTiles = false } });
        Assert.True(tiles.RebuildViewModels);
        Assert.False(tiles.ReconcileAppBar);
    }
}
