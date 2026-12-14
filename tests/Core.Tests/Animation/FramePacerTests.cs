using Koy.Core.Animation;

namespace Koy.Core.Tests.Animation;

public class FramePacerTests
{
    [Theory]
    [InlineData(60, 1)]
    [InlineData(75, 1)]
    [InlineData(90, 1)]
    [InlineData(100, 1)]
    [InlineData(120, 2)]
    [InlineData(144, 2)]
    [InlineData(165, 2)]
    [InlineData(240, 4)]
    public void Stride_keeps_at_least_60_steps_on_whole_refresh_multiples(int hz, int expected)
    {
        Assert.Equal(expected, FramePacer.Stride(1.0 / hz));
    }

    [Fact]
    public void Stride_tolerates_jittery_120hz_interval()
    {
        Assert.Equal(2, FramePacer.Stride(0.0084));
    }

    [Fact]
    public void Stride_without_estimate_steps_every_frame()
    {
        Assert.Equal(1, FramePacer.Stride(0));
        Assert.Equal(1, FramePacer.Stride(double.NaN));
    }

    [Fact]
    public void Steps_every_second_frame_at_144hz_with_even_dt()
    {
        var pacer = new FramePacer(60);
        var frame = TimeSpan.FromSeconds(1.0 / 144);
        var t = TimeSpan.FromSeconds(10);
        Assert.Null(pacer.Tick(t));

        var steps = new List<double>();
        for (var i = 0; i < 144; i++)
        {
            t += frame;
            if (pacer.Tick(t) is { } dt)
                steps.Add(dt);
        }

        // İlk karede tahmin yok (her kare), sonra 2 karede bir: ~72 adım, hepsi aynı aralıkta.
        Assert.InRange(steps.Count, 71, 74);
        foreach (var dt in steps.Skip(2))
            Assert.Equal(2.0 / 144, dt, 6);
        Assert.InRange(steps.Sum(), 0.98, 1.0);
    }

    [Fact]
    public void Missed_frames_count_as_refreshes_and_do_not_lower_the_stride()
    {
        // 144 Hz, yazılımla çizimde ara sıra kaçan kare: 7, 14, 7, 7, 21, 7 ms ... adım hep en az 2 yenileme sonra atılır.
        var pacer = new FramePacer(60);
        var frame = 1.0 / 144;
        var t = TimeSpan.FromSeconds(1);
        pacer.Tick(t);
        int[] pattern = [1, 2, 1, 1, 3, 1, 1, 2, 1, 1];
        var steps = new List<double>();
        for (var r = 0; r < 20; r++)
        {
            foreach (var n in pattern)
            {
                t += TimeSpan.FromSeconds(frame * n);
                if (pacer.Tick(t) is { } dt)
                    steps.Add(dt);
            }
        }

        Assert.InRange(pacer.RefreshInterval, frame * 0.99, frame * 1.1);
        foreach (var dt in steps.Skip(2))
            Assert.True(dt >= 2 * frame - 1e-6, $"adım {dt * 1000:F1} ms");
    }

    [Fact]
    public void Interval_estimate_rises_when_moving_to_a_slower_screen()
    {
        var pacer = new FramePacer(60);
        var t = TimeSpan.Zero;
        pacer.Tick(t);
        for (var i = 0; i < 50; i++)
        {
            t += TimeSpan.FromSeconds(1.0 / 144);
            pacer.Tick(t);
        }

        var count = 0;
        for (var i = 0; i < 600; i++)
        {
            t += TimeSpan.FromSeconds(1.0 / 60);
            if (pacer.Tick(t) is not null && i >= 300)
                count++;
        }

        // 60 Hz'e geçince birkaç saniyede her kare yeniden adım olur.
        Assert.Equal(300, count);
    }

    [Fact]
    public void Steps_every_frame_at_60hz()
    {
        var pacer = new FramePacer(60);
        var t = TimeSpan.Zero;
        pacer.Tick(t);
        var count = 0;
        for (var i = 0; i < 60; i++)
        {
            t += TimeSpan.FromSeconds(1.0 / 60);
            if (pacer.Tick(t) is not null)
                count++;
        }

        Assert.Equal(60, count);
    }

    [Fact]
    public void Repeated_rendering_time_adds_no_time()
    {
        var pacer = new FramePacer(60);
        var t = TimeSpan.FromSeconds(1);
        pacer.Tick(t);
        t += TimeSpan.FromSeconds(1.0 / 60);
        Assert.NotNull(pacer.Tick(t));
        Assert.Null(pacer.Tick(t));
        Assert.Null(pacer.Tick(t));
        t += TimeSpan.FromSeconds(1.0 / 60);
        Assert.Equal(1.0 / 60, pacer.Tick(t)!.Value, 6);
    }

    [Fact]
    public void Long_gap_takes_one_small_step_instead_of_jumping()
    {
        var pacer = new FramePacer(60);
        var t = TimeSpan.FromSeconds(1);
        pacer.Tick(t);
        t += TimeSpan.FromSeconds(0.5);
        Assert.Equal(1.0 / 60, pacer.Tick(t)!.Value, 6);
    }

    [Fact]
    public void Reset_forgets_previous_time()
    {
        var pacer = new FramePacer(60);
        pacer.Tick(TimeSpan.FromSeconds(1));
        pacer.Reset();
        Assert.Null(pacer.Tick(TimeSpan.FromSeconds(5)));
        Assert.NotNull(pacer.Tick(TimeSpan.FromSeconds(5 + 1.0 / 60)));
    }

    [Fact]
    public void Every_frame_pacer_never_skips()
    {
        var pacer = new FramePacer(int.MaxValue);
        var t = TimeSpan.Zero;
        pacer.Tick(t);
        for (var i = 0; i < 20; i++)
        {
            t += TimeSpan.FromSeconds(1.0 / 144);
            Assert.NotNull(pacer.Tick(t));
        }
    }
}
