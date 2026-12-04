using Koy.Core.Animation;
using Koy.Core.Notch;

namespace Koy.Core.Tests.Notch;

public class NotchGraphiteTests
{
    private static Spring ShapeSpring(double initial) => new(initial)
    {
        Stiffness = NotchGraphite.SpringStiffness,
        Damping = 2 * Math.Sqrt(NotchGraphite.SpringStiffness),
        RestThreshold = NotchGraphite.RestThreshold,
        VelocityThreshold = NotchGraphite.VelocityThreshold,
    };

    // 60 fps adımlarla yürütür; durana kadar geçen süreyi ve hedefi aşan en büyük miktarı verir.
    private static (double Seconds, double Overshoot) Run(Spring spring, double target)
    {
        var opening = target > spring.Value;
        spring.Target = target;
        var t = 0.0;
        var overshoot = 0.0;
        while (spring.Step(1.0 / 60) && t < 5)
        {
            t += 1.0 / 60;
            overshoot = Math.Max(overshoot, opening ? spring.Value - target : target - spring.Value);
        }

        return (t, overshoot);
    }

    [Theory]
    [InlineData(NotchSizePolicy.CollapsedWidth, NotchLayout.ExpandedWidth)]
    [InlineData(NotchLayout.ExpandedWidth, NotchSizePolicy.CollapsedWidth)]
    [InlineData(NotchSizePolicy.CollapsedHeight, NotchLayout.ExpandedHeight)]
    [InlineData(NotchSizePolicy.CollapsedWidth, NotchLayout.CardWidth)]
    public void Shape_spring_settles_within_600_ms_without_bouncing(double from, double to)
    {
        var (seconds, overshoot) = Run(ShapeSpring(from), to);

        Assert.InRange(seconds, 0.3, 0.6);
        Assert.Equal(0, overshoot, 3);
    }

    [Fact]
    public void Reversing_mid_flight_keeps_velocity_and_does_not_undershoot()
    {
        var spring = ShapeSpring(NotchSizePolicy.CollapsedWidth);
        spring.Target = NotchLayout.ExpandedWidth;
        for (var i = 0; i < 12; i++) // 200 ms açılış
            spring.Step(1.0 / 60);
        var velocity = spring.Velocity;

        spring.Target = NotchSizePolicy.CollapsedWidth;

        // Hız sıfırlanmaz: yön değişimi bir karede kırılmaz, yay yavaşlayıp döner.
        Assert.Equal(velocity, spring.Velocity);
        Assert.True(velocity > 0);
        var (_, overshoot) = Run(spring, NotchSizePolicy.CollapsedWidth);
        Assert.Equal(0, overshoot, 3);
    }

    [Fact]
    public void Velocity_threshold_defaults_to_rest_threshold()
    {
        var spring = new Spring(0) { RestThreshold = 0.5 };
        spring.Target = 0.4;

        Assert.True(spring.IsAtRest);
        spring.Kick(0.6);
        Assert.False(spring.IsAtRest);
    }

    [Fact]
    public void Separate_velocity_threshold_rests_on_slow_drift()
    {
        var spring = new Spring(0) { RestThreshold = 0.25, VelocityThreshold = 5 };
        spring.Kick(4);

        Assert.True(spring.IsAtRest);
    }

    [Fact]
    public void Pinned_is_the_default_and_sits_on_the_edge_while_the_floating_island_is_ten_dip_below()
    {
        // Burhan, 2026-12-04: 0.3 çentikte biçim seçimi kalır, varsayılan ekrana yapışık.
        Assert.Equal(NotchStyleMode.Pinned, new Koy.Core.Settings.NotchSettings().Style);
        Assert.Equal(0, NotchGraphite.TopOffset(NotchStyleMode.Pinned));
        Assert.Equal(10, NotchGraphite.TopOffset(NotchStyleMode.Floating));
    }

    [Fact]
    public void Edge_trigger_covers_the_gap_above_the_island()
    {
        // 150 % ölçekte 10 DIP = 15 piksel + 2 piksellik kenar; yapışıkta yalnız kenar.
        Assert.Equal(17, NotchGraphite.EdgeTriggerBottomPixels(NotchStyleMode.Floating, dpiScaleY: 1.5));
        Assert.Equal(NotchStyle.EdgeTriggerPixels, NotchGraphite.EdgeTriggerBottomPixels(NotchStyleMode.Pinned, dpiScaleY: 1.5));
    }

    [Fact]
    public void Floating_closed_surfaces_are_full_pills_and_the_open_island_has_40_dip_corners()
    {
        var collapsed = NotchSizePolicy.Resolve(NotchState.Collapsed, osdActive: false, osdIsCard: false, isMusicPlaying: false);
        var card = NotchSizePolicy.Resolve(NotchState.Collapsed, osdActive: true, osdIsCard: true, isMusicPlaying: false);
        var hud = NotchSizePolicy.Resolve(NotchState.Collapsed, osdActive: true, osdIsCard: false, isMusicPlaying: false);
        var open = NotchSizePolicy.Resolve(NotchState.Expanded, osdActive: false, osdIsCard: false, isMusicPlaying: false);

        Assert.Equal(collapsed.Height / 2, NotchGraphite.CornerRadius(NotchStyleMode.Floating, collapsed));
        Assert.Equal(card.Height / 2, NotchGraphite.CornerRadius(NotchStyleMode.Floating, card));
        Assert.Equal(hud.Height / 2, NotchGraphite.CornerRadius(NotchStyleMode.Floating, hud));
        Assert.Equal(40, NotchGraphite.CornerRadius(NotchStyleMode.Floating, open));
    }

    [Fact]
    public void Pinned_notch_keeps_the_eared_shape_corner_table()
    {
        foreach (var size in new[]
        {
            NotchSizePolicy.Resolve(NotchState.Collapsed, osdActive: false, osdIsCard: false, isMusicPlaying: false),
            NotchSizePolicy.Resolve(NotchState.Collapsed, osdActive: true, osdIsCard: true, isMusicPlaying: false),
            NotchSizePolicy.Resolve(NotchState.Expanded, osdActive: false, osdIsCard: false, isMusicPlaying: false),
        })
            Assert.Equal(size.PinnedRadius, NotchGraphite.CornerRadius(NotchStyleMode.Pinned, size));
        Assert.Equal(NotchStyle.PinnedEarRadius, NotchStyle.EarRadius(NotchStyleMode.Pinned));
    }

    [Theory]
    [InlineData(19041, false)]
    [InlineData(19045, false)]
    [InlineData(22000, true)]
    [InlineData(26200, true)]
    public void Depth_is_flat_on_windows_10(int build, bool depth) =>
        Assert.Equal(depth, NotchGraphite.UsesDepth(build));

    [Theory]
    [InlineData(NotchState.Collapsed, false, true, true, true)]
    [InlineData(NotchState.Collapsed, false, false, true, false)] // müzik yok: süre adanın içinde
    [InlineData(NotchState.Collapsed, false, true, false, false)] // zamanlayıcı yok
    [InlineData(NotchState.Collapsed, true, true, true, false)]   // gösterge / kart
    [InlineData(NotchState.Peek, false, true, true, false)]
    [InlineData(NotchState.Expanded, false, true, true, false)]
    public void Second_activity_bubble_only_with_music_and_a_running_timer(NotchState state, bool osd, bool music, bool timer, bool expected) =>
        Assert.Equal(expected, NotchGraphite.ShowSecondActivity(state, osd, music, timer));

    [Fact]
    public void Bubble_detaches_from_the_islands_right_edge_and_stays_on_the_canvas()
    {
        var width = NotchSizePolicy.CollapsedPlayingWidth;
        var shown = NotchGraphite.BubbleCenterX(width);
        var hidden = NotchGraphite.BubbleHiddenCenterX(width);

        Assert.Equal(width / 2 + NotchGraphite.BubbleGap + NotchGraphite.BubbleSize / 2, shown);
        // Gizliyken tamamen adanın içinde (ada üstte çizilir), görünürken tamamen dışında.
        Assert.True(hidden + NotchGraphite.BubbleSize / 2 <= width / 2);
        Assert.True(shown - NotchGraphite.BubbleSize / 2 > width / 2);
        Assert.True(shown + NotchGraphite.BubbleSize / 2 <= NotchLayout.CanvasWidth / 2);
    }

    [Fact]
    public void Content_enters_in_order_without_overshoot_and_finishes_with_the_shape()
    {
        Assert.Equal(0, NotchGraphite.EntranceProgress(0, 0.10));
        Assert.True(NotchGraphite.EntranceProgress(0, 0.25) > NotchGraphite.EntranceProgress(1, 0.25));
        for (var t = 0.0; t < 1; t += 0.005)
            Assert.InRange(NotchGraphite.EntranceProgress(1, t), 0, 1);
        Assert.Equal(1, NotchGraphite.EntranceProgress(1, NotchGraphite.EntranceTotalSeconds(2)));
        // İki parça (üst satır, sayfa) şekil yayıyla aynı bütçede biter: ≤600 ms.
        Assert.InRange(NotchGraphite.EntranceTotalSeconds(2), 0.3, 0.6);
        Assert.InRange(NotchGraphite.EntranceStep, 0.030, 0.040);
    }
}
