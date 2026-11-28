using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Koy.App.Features.Notch;

/// <summary>
/// Çentik görünümü (0.3 Grafit Ada önizlemesi). İki kalıtılan ekli özellik NotchWindow kökünde bir kez atanır, sayfalar
/// ve şablonlar (DataTemplate içi dahil) okur: <see cref="IsGraphiteProperty"/> yerleşim ve köşe kararları için,
/// <see cref="DepthProperty"/> ışık / gölge çizgisi / kapak sızıntısı için (Windows 10'da kapalı, düz renk).
/// Bayrak kapalıyken ikisi de false: eski çentik aynen çizilir.
/// </summary>
public static class NotchLook
{
    public static readonly DependencyProperty IsGraphiteProperty =
        DependencyProperty.RegisterAttached("IsGraphite", typeof(bool), typeof(NotchLook),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DepthProperty =
        DependencyProperty.RegisterAttached("Depth", typeof(bool), typeof(NotchLook),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static bool GetIsGraphite(DependencyObject d) => (bool)d.GetValue(IsGraphiteProperty);
    public static void SetIsGraphite(DependencyObject d, bool value) => d.SetValue(IsGraphiteProperty, value);
    public static bool GetDepth(DependencyObject d) => (bool)d.GetValue(DepthProperty);
    public static void SetDepth(DependencyObject d, bool value) => d.SetValue(DepthProperty, value);

    /// <summary>Kabarık yüzeyin üst kenar ışığı: beyaz %10.</summary>
    public static readonly Color RaisedLight = Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);

    /// <summary>Kabarık parçanın üst kenar çizgisi (şablonlarda <c>BorderThickness="0,1,0,0"</c> ile).</summary>
    public static readonly Brush RaisedLightBrush = Frozen(new SolidColorBrush(RaisedLight));

    /// <summary>Yuvarlak kabarık düğmenin kenar ışığı: üstte %10, ortaya doğru söner (elips kalemi için).</summary>
    public static readonly Brush RaisedLightFade = Frozen(new LinearGradientBrush(
        new GradientStopCollection { new(RaisedLight, 0), new(Color.FromArgb(0, 0xFF, 0xFF, 0xFF), 0.3) },
        new Point(0, 0), new Point(0, 1)));

    /// <summary>İçe gömük oyuğun üst iç kenarı: siyah %60 (CSS inset gölgesinin bulanıksız karşılığı).</summary>
    public static readonly Brush WellEdgeBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)));

    /// <summary>Kabarık yüzeyin altındaki 2 px düz gölge çizgisi: siyah %50 (bulanıklık yok, efekt yok).</summary>
    public static readonly Brush ShadowLine = Frozen(new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)));

    public const double ShadowOffset = 2;

    internal static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    /// <summary>
    /// Yuvarlak dikdörtgenin üst kenarına 1 px ışık: dikey gradyanlı kalem, köşe yayları aşağı indikçe söner
    /// (CSS <c>inset 0 1px 0</c> karşılığı). Kalem dikdörtgenin içine yarım piksel kaydırılır, dışarı taşmaz.
    /// </summary>
    internal static void DrawTopLight(DrawingContext dc, Rect bounds, double radius)
    {
        if (bounds.Width <= 1 || bounds.Height <= 1)
            return;

        var fade = Math.Max(2, Math.Min(radius, bounds.Height / 2));
        var brush = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(0, bounds.Top),
            EndPoint = new Point(0, bounds.Top + fade),
        };
        brush.GradientStops.Add(new GradientStop(RaisedLight, 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0xFF, 0xFF, 0xFF), 1));
        brush.Freeze();
        var pen = new Pen(brush, 1);
        pen.Freeze();
        var inner = new Rect(bounds.X + 0.5, bounds.Y + 0.5, bounds.Width - 1, bounds.Height - 1);
        var r = Math.Max(0, radius - 0.5);
        dc.DrawRoundedRectangle(null, pen, inner, r, r);
    }
}

/// <summary>
/// Çentik sayfalarındaki kart. Bayrak kapalıyken düz <see cref="Border"/> (davranış ve çizim aynen). Grafit'te
/// (derinlik açıkken) altına 2 px düz gölge çizgisi, üst kenarına 1 px ışık çizer: kabarık karo. Renkler token'dan
/// (KoyNotch*Card, Grafit sözlüğünde #1C1B1E). Shader efekti yok (DropShadowEffect D3D yığınını yüklüyor).
/// </summary>
public class NotchTile : Border
{
    protected override void OnRender(DrawingContext dc)
    {
        var depth = NotchLook.GetDepth(this);
        var rect = new Rect(RenderSize);
        var radius = CornerRadius.TopLeft;
        if (depth && rect.Width > 0 && rect.Height > 0)
        {
            // Gölge çizgisi: 2 px aşağı kaymış koyu kopya; üstüne karo çizilince yalnız alttaki hilal görünür.
            var shadow = rect;
            shadow.Offset(0, NotchLook.ShadowOffset);
            dc.DrawRoundedRectangle(NotchLook.ShadowLine, null, shadow, radius, radius);
        }

        base.OnRender(dc);

        if (depth)
            NotchLook.DrawTopLight(dc, rect, radius);
    }
}
