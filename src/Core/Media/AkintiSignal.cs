namespace Koy.Core.Media;

/// <summary>Akıntı'nın üç izi aynı zarfı ve hareketi paylaşır. Ses, zarfın boyunu yumuşakça değiştirir.</summary>
public sealed class AkintiSignal
{
    // Her dalgada 22 parça. 160 parçalı çizime göre 64 DIP yükseklikte fark 0,75 DIP altında.
    public const int Segments = 110;
    private static readonly Harmonics[] Basis = CreateBasis();
    private readonly Harmonics[] _layers = new Harmonics[3];
    private double _energy;

    public AkintiSignal() => UpdateLayers();
    public double Phase { get; private set; }

    public static double LevelEnergy(ReadOnlySpan<float> levels)
    {
        double sum = 0;
        foreach (var level in levels)
        {
            if (float.IsFinite(level) && level > 0.01f)
                sum += Math.Min(1, level * level);
        }
        return sum > 0 ? Math.Sqrt(sum / levels.Length) : 0;
    }

    // Sessizlikte biçimi koru. Uzun duraklamadan sonra atlanan süreyi tek kareye yükleme.
    public bool Advance(ReadOnlySpan<float> levels, double seconds) => AdvanceEnergy(LevelEnergy(levels), seconds);

    public bool AdvanceEnergy(double target, double seconds)
    {
        if (!(target > 0 && target <= 1) || !double.IsFinite(seconds) || seconds <= 0)
            return false;

        var dt = Math.Min(seconds, 0.1);
        _energy += (target - _energy) * (1 - Math.Exp(-dt * (target > _energy ? 12 : 5)));
        Phase = (Phase + Math.PI * dt) % Math.Tau;
        UpdateLayers();
        return true;
    }

    /// <summary>Merkezden uzaklık, en yüksek genliğin oranı olarak. İzler 0,22 radyan aralıkla akar.</summary>
    public double Sample(int index, int layer) => Basis[index].Combine(in _layers[layer]);

    // sin(x + t) = sin(x)cos(t) + cos(x)sin(t). Zarf ve konum sabit, yalnız faz kareyle değişir.
    private readonly record struct Harmonics(double A, double B, double C, double D)
    {
        public double Combine(in Harmonics other) => A * other.A + B * other.B + C * other.C + D * other.D;
    }

    private void UpdateLayers()
    {
        var gain = (18 + 4 * _energy) / 22;
        for (var layer = 0; layer < _layers.Length; layer++)
        {
            var amplitude = gain * (layer switch { 0 => 1, 1 => 0.91, _ => 0.81 });
            var offset = layer * 0.22 - Phase;
            var (sin, cos) = Math.SinCos(offset);
            var (sin2, cos2) = Math.SinCos(2 * offset + 0.48);
            _layers[layer] = new(amplitude * cos, amplitude * sin, amplitude * cos2, amplitude * sin2);
        }
    }

    public const double DotRadius = 4.25;

    public double VertexY(int index, int layer, double height)
    {
        var center = height / 2;
        var amplitude = Math.Clamp(center - DotRadius, 0, Math.Min(22, center * 0.75));
        return center + amplitude * Sample(index, layer);
    }

    /// <summary>Nokta, çizilen ana izin iki köşesi arasındadır. Kenarda da görünen x konumundan örneklenir.</summary>
    public (double X, double Y, double Radius) DotAt(double progress, double width, double height)
    {
        if (width <= 0 || height <= 0 || !double.IsFinite(width) || !double.IsFinite(height))
            return default;

        var radius = Math.Min(DotRadius, Math.Min(width, height) / 2);
        var x = Math.Clamp(double.IsFinite(progress) ? progress * width : 0, radius, width - radius);
        var position = x / width * Segments;
        var left = Math.Min((int)position, Segments - 1);
        var from = VertexY(left, 0, height);
        var to = VertexY(left + 1, 0, height);
        return (x, from + (to - from) * (position - left), radius);
    }

    private static Harmonics[] CreateBasis()
    {
        var basis = new Harmonics[Segments + 1];
        for (var i = 1; i < Segments; i++)
        {
            var x = (double)i / Segments;
            var envelope = Math.Pow(Math.Sin(Math.PI * x), 0.45) * (0.78 + 0.22 * Math.Sin(17 * x + 1.1));
            var (sin, cos) = Math.SinCos(5 * Math.Tau * x);
            var (sin2, cos2) = Math.SinCos(10 * Math.Tau * x);
            basis[i] = new(0.8 * envelope * sin, 0.8 * envelope * cos, 0.2 * envelope * sin2, 0.2 * envelope * cos2);
        }
        return basis;
    }
}
