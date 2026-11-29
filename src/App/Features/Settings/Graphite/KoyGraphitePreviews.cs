using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Koy.App.Resources;
using Koy.Core.Appearance;

namespace Koy.App.Features.Settings.Graphite;

/// <summary>
/// Önizleme ve küçük resimlerin ortak parçaları. Hepsi düz şekil (Border, Ellipse, metin); efekt, bulanıklık ve gölge
/// yok, fırçalar dondurulmuş. Çentik ve dock her temada koyu çizilir (gerçek yüzeyleri gibi).
/// </summary>
internal static class GraphiteShapes
{
    public static readonly Brush Island = KoyGraphiteResources.Solid("#131214");
    public static readonly Brush Raised = KoyGraphiteResources.Solid("#2A2729");
    public static readonly Brush Tile = KoyGraphiteResources.Solid("#1C1B1E");
    public static readonly Brush Light = KoyGraphiteResources.Solid("#F5F4F2");
    public static readonly Brush Muted = KoyGraphiteResources.Solid("#ACA8A2");
    public static readonly Brush Dim = KoyGraphiteResources.Solid("#47FFFFFF");
    public static readonly Brush Ok = KoyGraphiteResources.Solid("#4ADE80");
    public static readonly Brush EdgeLight = KoyGraphiteResources.Solid("#2EFFFFFF");
    public static readonly Brush Badge = KoyGraphiteResources.Solid("#D9131214");
    public static readonly Brush AlbumTint = Gradient("#5AC2703D", "#1A5A3A22");
    public static readonly Brush AmbientTint = Gradient("#5A3B82F6", "#3A8B5CF6");
    public static readonly Brush AlbumSwatch = Gradient("#FFC2703D", "#FF5A3A22");
    public static readonly Brush AmbientSwatch = Gradient("#FF3B82F6", "#FF8B5CF6");
    public static readonly Brush WarmWallpaper = Radial("#5A3A22", "#2A1E18", "#0F0D0C");
    public static readonly Brush CoolWallpaper = Radial("#1E3A5F", "#16213A", "#0C0F18");
    public static readonly Brush DesktopWallpaper = Radial("#3B4F7A", "#1F2A44", "#0D1220");
    public static readonly Brush Stripes = MakeStripes();

    public static Border Box(double w, double h, double r, Brush fill, Thickness? margin = null, HorizontalAlignment ha = HorizontalAlignment.Center, VerticalAlignment va = VerticalAlignment.Center) =>
        new() { Width = w, Height = h, CornerRadius = new CornerRadius(r), Background = fill, Margin = margin ?? default, HorizontalAlignment = ha, VerticalAlignment = va };

    public static TextBlock Text(string text, double size, Brush fg, FontWeight? weight = null) =>
        new() { Text = text, FontSize = size, Foreground = fg, FontWeight = weight ?? FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Kabarık parçanın 1 px üst ışığı (Windows 10'da çizilmez).</summary>
    public static Border WithLight(Border box, bool depth)
    {
        if (depth)
        {
            box.BorderBrush = EdgeLight;
            box.BorderThickness = new Thickness(0, 1, 0, 0);
        }
        return box;
    }

    /// <summary>Örnek saat (önizleme sabittir; gerçek saat akmaz, boşta iş yok).</summary>
    public const string SampleTime = "16:04";

    public static string SampleDay => new DateTime(2026, 11, 27).ToString("ddd", CultureInfo.CurrentCulture);

    private static LinearGradientBrush Gradient(string from, string to)
    {
        var b = new LinearGradientBrush(KoyGraphiteResources.Parse(from), KoyGraphiteResources.Parse(to), 0);
        b.Freeze();
        return b;
    }

    private static RadialGradientBrush Radial(string a, string b, string c)
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.3, 1),
            GradientOrigin = new Point(0.3, 1),
            RadiusX = 1.2,
            RadiusY = 1.1,
            GradientStops = { new(KoyGraphiteResources.Parse(a), 0), new(KoyGraphiteResources.Parse(b), 0.48), new(KoyGraphiteResources.Parse(c), 1) },
        };
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush MakeStripes()
    {
        var b = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops = { new(KoyGraphiteResources.Parse("#3B82F6"), 0), new(KoyGraphiteResources.Parse("#F472B6"), 0.5), new(KoyGraphiteResources.Parse("#F59E0B"), 1) },
        };
        b.Freeze();
        return b;
    }
}

/// <summary>Seçenek kartlarının küçük resimleri (tasarımdaki mini çentik, mini dock, tema / malzeme / köşe örnekleri).</summary>
internal static class GraphiteThumbs
{
    public static FrameworkElement NotchStyle(bool floating) =>
        floating
            ? GraphiteShapes.Box(54, 13, 6.5, GraphiteShapes.Raised, new Thickness(0, 6, 0, 0), va: VerticalAlignment.Top)
            : new Border { Width = 54, Height = 13, CornerRadius = new CornerRadius(0, 0, 7, 7), Background = GraphiteShapes.Raised, VerticalAlignment = VerticalAlignment.Top };

    public static FrameworkElement Swatch(Brush fill) => GraphiteShapes.Box(58, 16, 8, fill);

    public static FrameworkElement Idle(MiniNotchContent content)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        switch (content)
        {
            case MiniNotchContent.ClockAndBattery:
                row.Children.Add(GraphiteShapes.Text(GraphiteShapes.SampleTime, 10, GraphiteShapes.Light));
                row.Children.Add(GraphiteShapes.Text("  86%", 10, GraphiteShapes.Muted));
                break;
            case MiniNotchContent.RingClockDay:
                row.Children.Add(new Ellipse { Width = 9, Height = 9, Stroke = GraphiteShapes.Ok, StrokeThickness = 1.6, Margin = new Thickness(0, 0, 4, 0) });
                row.Children.Add(GraphiteShapes.Text(GraphiteShapes.SampleDay + " " + GraphiteShapes.SampleTime, 10, GraphiteShapes.Light));
                break;
            case MiniNotchContent.ClockOnly:
                row.Children.Add(GraphiteShapes.Text(GraphiteShapes.SampleTime, 10, GraphiteShapes.Light));
                break;
            default:
                row.Children.Add(GraphiteShapes.Text("···", 10, GraphiteShapes.Dim));
                break;
        }
        return new Border
        {
            Padding = new Thickness(8, 3, 8, 3),
            CornerRadius = new CornerRadius(9),
            Background = GraphiteShapes.Island,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = row,
        };
    }

    public static FrameworkElement DockStyle(bool fullWidth) =>
        fullWidth
            ? new Border { Height = 8, Background = GraphiteShapes.Raised, VerticalAlignment = VerticalAlignment.Bottom }
            : GraphiteShapes.Box(46, 9, 4.5, GraphiteShapes.Raised, new Thickness(0, 0, 0, 5), va: VerticalAlignment.Bottom);

    public static FrameworkElement Tiles(bool tiled)
    {
        var island = new Border { Width = 66, Height = 16, CornerRadius = new CornerRadius(8), Background = GraphiteShapes.Island, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var w in new[] { 12.0, 26, 12 })
        {
            row.Children.Add(tiled
                ? GraphiteShapes.Box(w, 10, 4, GraphiteShapes.Raised, new Thickness(1.5, 0, 1.5, 0))
                : GraphiteShapes.Box(w - 2, 3, 1.5, GraphiteShapes.Raised, new Thickness(2.5, 0, 2.5, 0)));
        }
        island.Child = row;
        return island;
    }

    public static FrameworkElement Proximity(MiniDockScene scene)
    {
        var g = new Grid();
        var windowBottom = scene.WindowEndsAboveDock ? 12 : 3;
        g.Children.Add(new Border { Margin = new Thickness(12, 4, 22, windowBottom), CornerRadius = new CornerRadius(3), Background = GraphiteShapes.Tile, BorderBrush = GraphiteShapes.EdgeLight, BorderThickness = new Thickness(1) });
        if (scene.HandleOnly)
            g.Children.Add(GraphiteShapes.Box(18, 2, 1, GraphiteShapes.Muted, new Thickness(0, 0, 0, 2), va: VerticalAlignment.Bottom));
        else
            g.Children.Add(new Border
            {
                Width = 38,
                Height = 7,
                CornerRadius = scene.Attached ? new CornerRadius(3.5, 3.5, 0, 0) : new CornerRadius(3.5),
                Background = KoyGraphiteResources.Solid("#3A3639"),
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, scene.Attached ? 0 : 3),
            });
        return g;
    }

    public static FrameworkElement Indicator(Koy.Core.Dock.DockIndicatorStyle style)
    {
        var g = new Grid { Width = 22, Height = 26, HorizontalAlignment = HorizontalAlignment.Center };
        if (style == Koy.Core.Dock.DockIndicatorStyle.Highlight)
            g.Children.Add(GraphiteShapes.Box(22, 22, 6, GraphiteShapes.Raised, va: VerticalAlignment.Top));
        g.Children.Add(GraphiteShapes.Box(14, 14, 4, GraphiteShapes.Stripes, new Thickness(0, 4, 0, 0), va: VerticalAlignment.Top));
        if (style == Koy.Core.Dock.DockIndicatorStyle.Dot)
            g.Children.Add(GraphiteShapes.Box(4, 4, 2, GraphiteShapes.Light, va: VerticalAlignment.Bottom));
        else if (style == Koy.Core.Dock.DockIndicatorStyle.Line)
            g.Children.Add(GraphiteShapes.Box(12, 3, 1.5, GraphiteShapes.Light, va: VerticalAlignment.Bottom));
        return g;
    }

    public static FrameworkElement Theme(AppTheme theme)
    {
        var dark = KoyGraphiteResources.Solid("#1C1B1E");
        var light = KoyGraphiteResources.Solid("#F2F1EF");
        if (theme != AppTheme.System)
            return GraphiteShapes.Box(56, 22, 5, theme == AppTheme.Dark ? dark : light);

        var g = new Grid { Width = 56, Height = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var l = new Border { Background = dark, CornerRadius = new CornerRadius(5, 0, 0, 5) };
        var r = new Border { Background = light, CornerRadius = new CornerRadius(0, 5, 5, 0) };
        Grid.SetColumn(r, 1);
        g.Children.Add(l);
        g.Children.Add(r);
        return g;
    }

    public static FrameworkElement Material(MaterialLevel level)
    {
        var g = new Grid { Width = 58, Height = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        g.Children.Add(new Border { CornerRadius = new CornerRadius(5), Background = GraphiteShapes.Stripes });
        g.Children.Add(new Border { CornerRadius = new CornerRadius(5), Margin = new Thickness(6, 4, 6, 4), Background = GraphiteShapes.Island, Opacity = MaterialSetting.SurfaceOpacity(level) });
        return g;
    }

    public static FrameworkElement Corner(CornerStyle style) =>
        new Border
        {
            Width = 44,
            Height = 22,
            CornerRadius = new CornerRadius(CornerRadii.For(style).Window / 1.6),
            BorderBrush = GraphiteShapes.Muted,
            BorderThickness = new Thickness(1.5),
            Background = GraphiteShapes.Tile,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
}

/// <summary>Önizlemenin alt köşelerindeki küçük etiketler: sol "Önizleme · seçenek", sağ "Seçili" ya da "Üzerine geldin".</summary>
internal sealed class PreviewCaption : Grid
{
    private readonly TextBlock _left = GraphiteShapes.Text("", 11, GraphiteShapes.Muted, FontWeights.Normal);
    private readonly TextBlock _right = GraphiteShapes.Text("", 11, GraphiteShapes.Muted, FontWeights.SemiBold);

    public PreviewCaption()
    {
        VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Thickness(12, 0, 12, 8);
        var left = new Border { Background = GraphiteShapes.Badge, CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 3, 9, 3), HorizontalAlignment = HorizontalAlignment.Left, Child = _left };
        var right = new Border { Background = GraphiteShapes.Badge, CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 3, 9, 3), HorizontalAlignment = HorizontalAlignment.Right, Child = _right };
        _left.TextTrimming = TextTrimming.CharacterEllipsis;
        left.MaxWidth = 380;
        Children.Add(left);
        Children.Add(right);
    }

    public void Set(string note, bool hovered)
    {
        _left.Text = note;
        _right.Text = Strings.Get(hovered ? "GraphitePreviewHovered" : "GraphitePreviewSelected");
        // Rozet zemini her temada koyu duvar kağıdı üzerinde (#D9131214); açık temada koyu metinle kontrast düşmesin.
        _right.Foreground = hovered ? KoyGraphiteResources.Solid("#60A5FA") : GraphiteShapes.Muted;
    }
}

/// <summary>Çentik sayfasının canlı önizlemesi: duvar kağıdının üstünde mini çentik (biçim, boştaki içerik, arka plan tonu).</summary>
public sealed class MiniNotchPreview : Border
{
    private readonly Border _notch;
    private readonly Border _tint = new() { CornerRadius = default };
    private readonly Grid _content = new();
    private readonly PreviewCaption _caption = new();
    private readonly GraphiteSpring _width;
    private readonly GraphiteSpring _top;
    private readonly GraphiteSpring _radius;
    private bool _pinned;

    public MiniNotchPreview()
    {
        Height = 106;
        ClipToBounds = true;
        Background = GraphiteShapes.WarmWallpaper;
        SetResourceReference(CornerRadiusProperty, "KoyRadiusRow");
        Margin = new Thickness(0, 12, 0, 10);

        _notch = new Border
        {
            Height = KoyGraphitePreview.NotchHeight,
            Background = GraphiteShapes.Island,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            ClipToBounds = true,
            Padding = new Thickness(14, 0, 14, 0),
        };
        var inner = new Grid();
        inner.Children.Add(_tint);
        inner.Children.Add(_content);
        _notch.Child = inner;

        var root = new Grid();
        root.Children.Add(_notch);
        root.Children.Add(_caption);
        Child = root;

        _width = new GraphiteSpring(196, KoyWindowGraphite.PreviewSeconds, v => _notch.Width = v, restThreshold: 0.25, distance: 100);
        _top = new GraphiteSpring(KoyGraphitePreview.NotchFloatingTop, KoyWindowGraphite.PreviewSeconds, v => _notch.Margin = new Thickness(0, v, 0, 0), restThreshold: 0.25, distance: 8);
        _radius = new GraphiteSpring(15, KoyWindowGraphite.PreviewSeconds, ApplyRadius, restThreshold: 0.25, distance: 15);
    }

    public void Update(MiniNotchShape shape, MiniNotchContent content, MiniNotchTint tint, string note, bool hovered, bool animate)
    {
        _pinned = shape.Top == 0;
        Move(_width, shape.Width, animate);
        Move(_top, shape.Top, animate);
        Move(_radius, _pinned ? shape.BottomRadius : shape.TopRadius, animate);
        ApplyRadius(_radius.Value);

        _tint.Background = tint switch
        {
            MiniNotchTint.Album => GraphiteShapes.AlbumTint,
            MiniNotchTint.Ambient => GraphiteShapes.AmbientTint,
            _ => null
        };
        _tint.Margin = new Thickness(-14, 0, -14, 0);
        _notch.BorderBrush = KoyGraphiteResources.UsesDepth ? GraphiteShapes.EdgeLight : null;
        _notch.BorderThickness = new Thickness(0, KoyGraphiteResources.UsesDepth && !_pinned ? 1 : 0, 0, 0);

        _content.Children.Clear();
        switch (content)
        {
            case MiniNotchContent.ClockAndBattery:
                var time = GraphiteShapes.Text(GraphiteShapes.SampleTime, 12, GraphiteShapes.Light);
                time.HorizontalAlignment = HorizontalAlignment.Left;
                var battery = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                battery.Children.Add(new Border { Width = 17, Height = 10, CornerRadius = new CornerRadius(3), BorderBrush = GraphiteShapes.Muted, BorderThickness = new Thickness(1.2), Padding = new Thickness(1.5), Child = new Border { Background = GraphiteShapes.Ok, CornerRadius = new CornerRadius(1.5), Width = 10, HorizontalAlignment = HorizontalAlignment.Left } });
                battery.Children.Add(GraphiteShapes.Text(" 86%", 11, GraphiteShapes.Muted, FontWeights.Normal));
                _content.Children.Add(time);
                _content.Children.Add(battery);
                break;
            case MiniNotchContent.RingClockDay:
                var ring = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                ring.Children.Add(new Ellipse { Width = 14, Height = 14, Stroke = GraphiteShapes.Ok, StrokeThickness = 2.2, Margin = new Thickness(0, 0, 6, 0) });
                ring.Children.Add(GraphiteShapes.Text("86%", 11, GraphiteShapes.Light));
                var day = GraphiteShapes.Text(GraphiteShapes.SampleDay + " " + GraphiteShapes.SampleTime, 12, GraphiteShapes.Light);
                day.HorizontalAlignment = HorizontalAlignment.Right;
                _content.Children.Add(ring);
                _content.Children.Add(day);
                break;
            case MiniNotchContent.ClockOnly:
                var only = GraphiteShapes.Text(GraphiteShapes.SampleTime, 12, GraphiteShapes.Light);
                only.HorizontalAlignment = HorizontalAlignment.Center;
                _content.Children.Add(only);
                break;
            default:
                var none = GraphiteShapes.Text("···", 10, GraphiteShapes.Dim);
                none.HorizontalAlignment = HorizontalAlignment.Center;
                _content.Children.Add(none);
                break;
        }

        _caption.Set(note, hovered);
    }

    private void ApplyRadius(double r)
    {
        _notch.CornerRadius = _pinned ? new CornerRadius(0, 0, r, r) : new CornerRadius(r);
        _tint.CornerRadius = _notch.CornerRadius;
    }

    internal static void Move(GraphiteSpring spring, double to, bool animate)
    {
        if (animate)
            spring.AnimateTo(to, KoyWindowGraphite.PreviewSeconds);
        else
            spring.SnapTo(to);
    }
}

/// <summary>Dock sayfasının canlı önizlemesi: örnek pencere ve mini dock (biçim, karolar, gösterge, pencere yaklaşınca).</summary>
public sealed class MiniDockPreview : Border
{
    private const double AreaWidth = 520;
    private readonly Grid _area = new() { Width = AreaWidth, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border _window;
    private readonly Border _dock;
    private readonly StackPanel _icons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _handle = GraphiteShapes.Box(44, 4, 2, GraphiteShapes.Muted, new Thickness(0, 0, 0, 4), va: VerticalAlignment.Bottom);
    private readonly TranslateTransform _dockShift = new();
    private readonly PreviewCaption _caption = new();
    private readonly GraphiteSpring _dockWidth;
    private readonly GraphiteSpring _dockY;
    private readonly GraphiteSpring _windowBottom;
    private bool _fullWidth;
    private bool _attached;

    public MiniDockPreview()
    {
        Height = 128;
        ClipToBounds = true;
        Background = GraphiteShapes.CoolWallpaper;
        SetResourceReference(CornerRadiusProperty, "KoyRadiusRow");
        Margin = new Thickness(0, 12, 0, 10);

        _window = new Border
        {
            Margin = new Thickness(70, 12, 110, 46),
            CornerRadius = new CornerRadius(6),
            Background = GraphiteShapes.Tile,
            BorderBrush = GraphiteShapes.EdgeLight,
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        var titleBar = GraphiteShapes.Box(double.NaN, 3, 1.5, GraphiteShapes.Dim, new Thickness(8, 7, 60, 0), HorizontalAlignment.Stretch, VerticalAlignment.Top);
        _window.Child = titleBar;

        _dock = new Border
        {
            Height = 30,
            Background = GraphiteShapes.Island,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            RenderTransform = _dockShift,
            Child = _icons,
        };

        _area.Children.Add(_window);
        _area.Children.Add(_handle);
        _area.Children.Add(_dock);
        var root = new Grid();
        root.Children.Add(_area);
        root.Children.Add(_caption);
        _caption.VerticalAlignment = VerticalAlignment.Top;
        _caption.Margin = new Thickness(12, 8, 12, 0);
        Child = root;

        _dockWidth = new GraphiteSpring(210, KoyWindowGraphite.PreviewSeconds, v => _dock.Width = v, restThreshold: 0.25, distance: 200);
        _dockY = new GraphiteSpring(-8, KoyWindowGraphite.PreviewSeconds, v => _dockShift.Y = v, restThreshold: 0.25, distance: 30);
        _windowBottom = new GraphiteSpring(46, KoyWindowGraphite.PreviewSeconds, v => _window.Margin = new Thickness(70, 34, 110, v), restThreshold: 0.25, distance: 30);
    }

    public void Update(MiniDockScene scene, bool tiles, Koy.Core.Dock.DockIndicatorStyle indicator, string note, bool hovered, bool animate)
    {
        _fullWidth = scene.FullWidth;
        _attached = scene.Attached;
        var height = scene.FullWidth ? 24 : 30;
        _dock.Height = height;
        _dock.CornerRadius = scene.FullWidth ? new CornerRadius(0) : scene.Attached ? new CornerRadius(12, 12, 0, 0) : new CornerRadius(15);
        _dock.BorderBrush = KoyGraphiteResources.UsesDepth && !scene.FullWidth ? GraphiteShapes.EdgeLight : null;
        _dock.BorderThickness = new Thickness(0, KoyGraphiteResources.UsesDepth ? 1 : 0, 0, 0);
        _handle.Visibility = scene.HandleOnly ? Visibility.Visible : Visibility.Collapsed;

        var dockY = scene.HandleOnly ? height + 6 : scene.Attached ? 0 : -8;
        var windowBottom = scene.WindowEndsAboveDock ? height + 2 : scene.HandleOnly ? 10 : 14;
        MiniNotchPreview.Move(_dockWidth, scene.FullWidth ? AreaWidth : 210, animate);
        MiniNotchPreview.Move(_dockY, dockY, animate);
        MiniNotchPreview.Move(_windowBottom, windowBottom, animate);

        BuildIcons(tiles && !scene.FullWidth, indicator, scene.FullWidth);
        _caption.Set(note, hovered);
    }

    private void BuildIcons(bool tiles, Koy.Core.Dock.DockIndicatorStyle indicator, bool fullWidth)
    {
        _icons.Children.Clear();
        var size = fullWidth ? 14.0 : 16.0;
        var groups = new[] { 1, 4, 1 };
        var active = 1;
        var index = 0;
        foreach (var count in groups)
        {
            var group = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            for (var i = 0; i < count; i++, index++)
                group.Children.Add(Icon(size, index == active ? indicator : (Koy.Core.Dock.DockIndicatorStyle?)null, index == 2));
            if (tiles)
            {
                _icons.Children.Add(GraphiteShapes.WithLight(new Border { Background = GraphiteShapes.Tile, CornerRadius = new CornerRadius(8), Padding = new Thickness(3, 1, 3, 1), Margin = new Thickness(2, 0, 2, 0), Child = group }, KoyGraphiteResources.UsesDepth));
            }
            else
            {
                if (_icons.Children.Count > 0)
                    _icons.Children.Add(GraphiteShapes.Box(1, 14, 0.5, GraphiteShapes.Dim, new Thickness(4, 0, 4, 0)));
                _icons.Children.Add(group);
            }
        }
    }

    private static Grid Icon(double size, Koy.Core.Dock.DockIndicatorStyle? indicator, bool running)
    {
        var g = new Grid { Width = size + 6, Height = 26 };
        if (indicator == Koy.Core.Dock.DockIndicatorStyle.Highlight)
            g.Children.Add(GraphiteShapes.Box(size + 6, size + 6, 6, GraphiteShapes.Raised));
        g.Children.Add(GraphiteShapes.Box(size, size, 4, GraphiteShapes.Stripes));
        if (indicator == Koy.Core.Dock.DockIndicatorStyle.Line)
            g.Children.Add(GraphiteShapes.Box(10, 2.5, 1.25, GraphiteShapes.Light, va: VerticalAlignment.Bottom));
        else if (indicator == Koy.Core.Dock.DockIndicatorStyle.Dot || running)
            g.Children.Add(GraphiteShapes.Box(3, 3, 1.5, GraphiteShapes.Light, va: VerticalAlignment.Bottom));
        return g;
    }
}

/// <summary>
/// Görünüm sayfasının canlı önizlemesi: duvar kağıdının üstünde mini Koy penceresi (tema, malzeme opaklığı, köşe), mini
/// çentik ve mini dock. "Windows 10 düz" düğmesi aynı seçimleri ışıksız ve gölge çizgisiz gösterir.
/// </summary>
public sealed class MiniDesktopPreview : Border
{
    private readonly Border _window;
    private readonly Border _sidebar;
    private readonly StackPanel _rows = new() { Margin = new Thickness(10, 12, 12, 0) };
    private readonly PreviewCaption _caption = new();
    private readonly Button _win10;
    private readonly GraphiteSpring _radius;
    private readonly GraphiteSpring _opacity;
    private bool _flat;
    private MiniDesktopLook _look;
    private string? _accentHex;

    public MiniDesktopPreview()
    {
        Height = 168;
        ClipToBounds = true;
        Background = GraphiteShapes.DesktopWallpaper;
        SetResourceReference(CornerRadiusProperty, "KoyRadiusRow");
        Margin = new Thickness(0, 12, 0, 10);

        var notch = GraphiteShapes.Box(120, 18, 9, GraphiteShapes.Island, new Thickness(0, 6, 0, 0), va: VerticalAlignment.Top);
        var dock = GraphiteShapes.Box(170, 20, 10, GraphiteShapes.Island, new Thickness(0, 0, 0, 8), va: VerticalAlignment.Bottom);

        _sidebar = new Border { Width = 46 };
        var body = new DockPanel();
        DockPanel.SetDock(_sidebar, System.Windows.Controls.Dock.Left);
        body.Children.Add(_sidebar);
        body.Children.Add(_rows);
        _window = new Border { Width = 250, Height = 96, Margin = new Thickness(0, 32, 0, 0), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, ClipToBounds = true, Child = body };

        _win10 = new Button { Cursor = System.Windows.Input.Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 10, 0) };
        _win10.SetResourceReference(StyleProperty, "SettingButtonStyle");
        _win10.Click += (_, _) =>
        {
            _flat = !_flat;
            Render();
        };

        var root = new Grid();
        root.Children.Add(notch);
        root.Children.Add(dock);
        root.Children.Add(_window);
        root.Children.Add(_win10);
        root.Children.Add(_caption);
        Child = root;

        _radius = new GraphiteSpring(6, KoyWindowGraphite.PreviewSeconds, v =>
        {
            // Kenar menüsü pencerenin sol köşelerini örtmesin: aynı yarıçap.
            _window.CornerRadius = new CornerRadius(v);
            _sidebar.CornerRadius = new CornerRadius(v, 0, 0, v);
        }, restThreshold: 0.1, distance: 8);
        _opacity = new GraphiteSpring(1, KoyWindowGraphite.PreviewSeconds, v => _window.Opacity = 0.55 + 0.45 * v, restThreshold: 0.005, distance: 0.3);
    }

    /// <summary>Windows 10 düz önizlemesi açık mı (anlık görüntü sahnesi için ayarlanabilir).</summary>
    public bool Flat
    {
        get => _flat;
        set
        {
            _flat = value;
            Render();
        }
    }

    public void Update(MiniDesktopLook look, string note, bool hovered, bool animate, string? accentHex = null)
    {
        _look = look;
        _accentHex = accentHex;
        MiniNotchPreview.Move(_radius, look.WindowRadius, animate);
        // Saydamlık seviyesi pencere tonunun opaklığıdır; önizlemede duvar kağıdının ne kadar göründüğü (bulanıklık yok).
        MiniNotchPreview.Move(_opacity, (look.SurfaceOpacity - 0.72) / 0.28, animate);
        _caption.Set(note, hovered);
        Render();
    }

    private void Render()
    {
        var depth = _look.Depth && !_flat;
        var p = KoyWindowGraphite.Palette(_look.Dark, depth);
        _window.Background = KoyGraphiteResources.Solid(p.Island);
        _window.BorderBrush = depth ? KoyGraphiteResources.Solid(p.EdgeLight) : KoyGraphiteResources.Solid(p.Hairline);
        _window.BorderThickness = new Thickness(depth ? 0 : 1, 1, depth ? 0 : 1, depth ? 0 : 1);
        _sidebar.Background = KoyGraphiteResources.Solid(p.Shell);

        _rows.Children.Clear();
        _rows.Children.Add(GraphiteShapes.Box(70, 6, 3, KoyGraphiteResources.Solid(p.Text), new Thickness(0, 0, 0, 8), HorizontalAlignment.Left));
        for (var i = 0; i < 2; i++)
        {
            var tile = new Border { Height = 22, Margin = new Thickness(0, 0, 0, 5), CornerRadius = new CornerRadius(5), Background = KoyGraphiteResources.Solid(p.Tile) };
            if (depth)
            {
                tile.BorderBrush = KoyGraphiteResources.EdgeBrush(p.EdgeLight, p.EdgeShadow);
                tile.BorderThickness = new Thickness(1);
            }
            else
            {
                tile.BorderBrush = KoyGraphiteResources.Solid(p.Hairline);
                tile.BorderThickness = new Thickness(1);
            }
            var knob = new Border { Width = 18, Height = 10, CornerRadius = new CornerRadius(5), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            if (_accentHex is not null)
                knob.Background = KoyGraphiteResources.Solid(_accentHex);
            else
                knob.SetResourceReference(BackgroundProperty, "KoyAccent");
            tile.Child = knob;
            _rows.Children.Add(tile);
        }

        _win10.Content = Strings.Get(_flat ? "GraphitePreviewWin11" : "GraphitePreviewWin10");
    }
}
