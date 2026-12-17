using System.Windows;
using System.Windows.Media;
using Koy.App.Features.Music;

namespace Koy.UiSnapshots;

// Ölçüm modelin varsaydığı noktayı değil, WPF'nin son karede tuttuğu geometriyi okur.
internal readonly record struct MusicFlowSample(double Ms, string Stage, double X, double Y, double Offset, double Flow)
{
    public static MusicFlowSample Read(AkintiWave wave, double ms, string stage, ref Point[] previous)
    {
        var drawing = VisualTreeHelper.GetDrawing(wave)
            ?? throw new InvalidOperationException("Akıntı henüz çizilmedi.");
        var shapes = drawing.Children.OfType<GeometryDrawing>();
        var dot = shapes.Select(s => s.Geometry).OfType<EllipseGeometry>().SingleOrDefault()?.Center
            ?? throw new InvalidOperationException($"Akıntı noktası yok ({ms:F1} ms, {stage}, görünür={wave.IsVisible}, nokta={wave.ShowPlayhead}).");
        var front = shapes.Last(s => s.Geometry is StreamGeometry);
        var path = PathGeometry.CreateFromGeometry(front.Geometry);
        var figure = path.Figures.SingleOrDefault()
            ?? throw new InvalidOperationException($"Ana dalga çizilmedi ({ms:F1} ms).");
        var points = new List<Point>(170) { figure.StartPoint };
        foreach (var segment in figure.Segments)
        {
            if (segment is PolyLineSegment poly)
                points.AddRange(poly.Points);
            else if (segment is LineSegment line)
                points.Add(line.Point);
        }

        var right = points.FindIndex(p => p.X > dot.X);
        if (right < 1)
            throw new InvalidOperationException("Oynatma noktası ön izin dışında.");
        var a = points[right - 1];
        var b = points[right];
        var y = a.Y + (b.Y - a.Y) * (dot.X - a.X) / (b.X - a.X);

        // Sağa giden dalgada yerel eğim ile zamandaki değişimin işareti terstir.
        double flow = 0;
        if (previous.Length == points.Count)
        {
            for (var i = 1; i < points.Count - 1; i++)
                flow -= (points[i + 1].Y - points[i - 1].Y) * (points[i].Y - previous[i].Y);
        }
        previous = points.ToArray();
        return new MusicFlowSample(ms, stage, dot.X, dot.Y, Math.Abs(y - dot.Y), flow);
    }
}
