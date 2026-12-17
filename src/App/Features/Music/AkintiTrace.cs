using System.Windows;
using System.Windows.Media;
using Koy.Core.Media;

namespace Koy.App.Features.Music;

/// <summary>Bir iz için tek çizgi. Aynı konumdaki iki renk durağı, ilerleme sınırında keskin geçiş verir.</summary>
internal sealed class AkintiTrace
{
    private readonly StreamGeometry _path = new();
    private readonly Point[] _vertices = new Point[AkintiSignal.Segments];
    private double _width;
    private readonly GradientStop _played = new();
    private readonly GradientStop _remaining = new();
    private readonly Pen _pen;

    public AkintiTrace(double thickness, double opacity)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
            GradientStops = { _played, _remaining },
            Opacity = opacity
        };
        _pen = new Pen(brush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
    }

    public void UpdateShape(AkintiSignal signal, int layer, Size size)
    {
        if (_width != size.Width)
        {
            _width = size.Width;
            for (var i = 0; i < _vertices.Length; i++)
                _vertices[i].X = _width * (i + 1) / AkintiSignal.Segments;
        }
        for (var i = 0; i < _vertices.Length; i++)
            _vertices[i].Y = signal.VertexY(i + 1, layer, size.Height);

        // Nokta dizisi iz ömrü boyunca aynı. WPF çizgiyi tek komutta alır.
        using var path = _path.Open();
        path.BeginFigure(new Point(0, size.Height / 2), false, false);
        path.PolyLineTo(_vertices, true, true);
    }

    public void Draw(DrawingContext dc, Color played, Color remaining, double progress)
    {
        if (_played.Color != played)
            _played.Color = played;
        if (_remaining.Color != remaining)
            _remaining.Color = remaining;
        if (_played.Offset != progress)
            _played.Offset = _remaining.Offset = progress;
        dc.DrawGeometry(null, _pen, _path);
    }
}
