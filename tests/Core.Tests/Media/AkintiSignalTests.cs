using Koy.Core.Media;

namespace Koy.Core.Tests.Media;

public class AkintiSignalTests
{
    [Fact]
    public void All_traces_stay_within_three_quarters_of_a_dip_of_the_original_polyline()
    {
        const int original = 160;
        const int current = AkintiSignal.Segments;
        var wave = new AkintiSignal();
        var oldY = new double[original + 1];
        var newY = new double[current + 1];
        var largest = 0.0;

        static double Interpolate(double[] values, double x)
        {
            var position = x * (values.Length - 1);
            var left = Math.Min((int)position, values.Length - 2);
            return values[left] + (position - left) * (values[left + 1] - values[left]);
        }

        // Maksimum genliğe yaklaş, ardından bir tam döngüde her iki çizginin tüm köşelerini karşılaştır.
        for (var i = 0; i < 120; i++)
            wave.Advance([1f], 1.0 / 60);
        for (var frame = 0; frame < 120; frame++)
        {
            wave.Advance([1f], 1.0 / 60);
            for (var layer = 0; layer < 3; layer++)
            {
                var amplitude = layer switch { 0 => 1, 1 => 0.91, _ => 0.81 };
                for (var i = 0; i <= original; i++)
                {
                    var x = (double)i / original;
                    var a = 5 * Math.Tau * x - wave.Phase + layer * 0.22;
                    var envelope = Math.Pow(Math.Sin(Math.PI * x), 0.45) * (0.78 + 0.22 * Math.Sin(17 * x + 1.1));
                    oldY[i] = 32 + 22 * amplitude * envelope * (0.8 * Math.Sin(a) + 0.2 * Math.Sin(2 * a + 0.48));
                }
                for (var i = 0; i <= current; i++)
                {
                    newY[i] = wave.VertexY(i, layer, 64);
                    largest = Math.Max(largest, Math.Abs(newY[i] - Interpolate(oldY, (double)i / current)));
                }
                for (var i = 0; i <= original; i++)
                    largest = Math.Max(largest, Math.Abs(oldY[i] - Interpolate(newY, (double)i / original)));
            }
        }
        Assert.InRange(largest, 0, 0.75);
    }

    [Fact]
    public void Silence_and_missing_samples_hold_the_shape()
    {
        var wave = new AkintiSignal();
        Assert.True(Math.Abs(wave.Sample(AkintiSignal.Segments / 4, 0)) > 0.2);
        Assert.True(wave.Advance([0.5f], 0.05));
        var held = wave.Sample(AkintiSignal.Segments / 4, 0);
        Assert.False(wave.Advance([], 0.1));
        Assert.False(wave.Advance([0, float.NaN, 0.005f], 0.1));
        Assert.Equal(held, wave.Sample(AkintiSignal.Segments / 4, 0));
    }

    [Theory]
    [InlineData(15)]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    [InlineData(144)]
    public void Flow_moves_half_a_cycle_per_second_at_each_render_rate(int hz)
    {
        var wave = new AkintiSignal();
        for (var i = 0; i < hz; i++)
            wave.Advance([0.25f, 0.8f], 1.0 / hz);
        Assert.Equal(Math.PI, wave.Phase, 8);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Each_trace_crosses_the_center_further_right_on_every_frame(int layer)
    {
        var wave = new AkintiSignal();
        // Sabit bir tepe yerine zarfın yüksekliğinden bağımsız olan sıfır geçişini izle.
        double Crossing()
        {
            for (var i = AkintiSignal.Segments * 36 / 100; i < AkintiSignal.Segments * 53 / 100; i++)
            {
                var left = wave.Sample(i, layer);
                var right = wave.Sample(i + 1, layer);
                if (left <= 0 && right > 0)
                    return i - left / (right - left);
            }
            throw new InvalidOperationException("İz merkezden geçmedi.");
        }

        var start = Crossing();
        var previous = start;
        for (var frame = 0; frame < 60; frame++)
        {
            wave.Advance([0.6f], 1.0 / 60);
            var current = Crossing();
            Assert.True(current > previous);
            previous = current;
        }
        // Doğrusal ara değer, zarf değiştikçe kesişimi bir segmentin yüzde biri kadar kaydırabilir.
        Assert.InRange(Math.Abs(previous - start - AkintiSignal.Segments / 10.0), 0, 0.02);
    }

    [Fact]
    public void Dot_follows_the_rendered_front_segment_at_every_phase()
    {
        var wave = new AkintiSignal();
        const double progress = 57.375 / AkintiSignal.Segments;
        var initial = wave.DotAt(progress, 524, 64);
        for (var frame = 0; frame < 15; frame++)
        {
            wave.Advance([0.8f], 1.0 / 30);
            var dot = wave.DotAt(progress, 524, 64);
            Assert.Equal(progress * 524, dot.X, 10);
            var value = 0.625 * wave.Sample(57, 0) + 0.375 * wave.Sample(58, 0);
            Assert.Equal(32 + 22 * value, dot.Y, 10);
        }
        Assert.NotEqual(initial.Y, wave.DotAt(progress, 524, 64).Y);
    }

    [Theory]
    [InlineData(-1, 524, 64, 4.25)]
    [InlineData(0, 524, 64, 4.25)]
    [InlineData(1, 524, 64, 519.75)]
    [InlineData(2, 524, 64, 519.75)]
    [InlineData(double.NaN, 524, 64, 4.25)]
    [InlineData(0.9, 3, 12, 1.5)]
    [InlineData(0.5, 80, 5, 40)]
    public void Dot_stays_inside_and_samples_at_the_visible_x(double progress, double width, double height, double expectedX)
    {
        var wave = new AkintiSignal();
        var dot = wave.DotAt(progress, width, height);
        Assert.Equal(expectedX, dot.X, 10);
        Assert.InRange(dot.Y, dot.Radius, height - dot.Radius);
        var segment = expectedX / width * AkintiSignal.Segments;
        var i = (int)segment;
        var t = segment - i;
        Assert.Equal((1 - t) * wave.VertexY(i, 0, height) + t * wave.VertexY(i + 1, 0, height), dot.Y, 10);
    }

    [Fact]
    public void Layers_share_endpoints_and_stay_within_the_envelope()
    {
        var wave = new AkintiSignal();
        for (var frame = 0; frame < 60; frame++)
        {
            wave.Advance([1], 1.0 / 30);
            for (var layer = 0; layer < 3; layer++)
            {
                Assert.Equal(0, wave.Sample(0, layer));
                Assert.Equal(0, wave.Sample(AkintiSignal.Segments, layer));
                for (var i = 1; i < AkintiSignal.Segments; i++)
                    Assert.InRange(wave.Sample(i, layer), -1, 1);
            }
        }
    }
}
