using System.Windows;
using System.Windows.Media;
using Koy.App.Resources;
using Koy.Core.Appearance;

namespace Koy.App.Features.Settings.Graphite;

/// <summary>
/// Koy penceresinin Grafit işareti. Kökte bir kez atanır, sayfalar ve şablonlar kalıtımla okur (anahtar düğmesinin
/// yayı <see cref="Motion"/>'da buna bakar). İşaretsiz pencerelerde (sihirbaz) bugünkü görünüm çizilir.
/// </summary>
public static class KoyGraphiteLook
{
    public static readonly DependencyProperty IsGraphiteProperty =
        DependencyProperty.RegisterAttached("IsGraphite", typeof(bool), typeof(KoyGraphiteLook),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetIsGraphite(DependencyObject d) => (bool)d.GetValue(IsGraphiteProperty);
    public static void SetIsGraphite(DependencyObject d, bool value) => d.SetValue(IsGraphiteProperty, value);
}

/// <summary>
/// 0.3 Grafit renkleri Koy penceresinin kendi kaynaklarına yazılır: sayfalardaki <c>DynamicResource Koy*</c> başvuruları
/// önce pencereye bakar, uygulama geneli (sağ alt menü, sihirbaz, çentik, dock) değişmez. Stiller (<c>SettingRowStyle</c>…)
/// aynı nesneler kalır; arama dizini onları kimlikle tanır. Yüksek karşıtlıkta uygulanmaz. Kaldırılınca yazılan her anahtar
/// silinir, pencere tema sözlüğüne döner.
/// </summary>
public static class KoyGraphiteResources
{
    /// <summary>Windows sürümü (derinlik kararı için). UiSnapshots Windows 10 düz görünümünü çizmek için değiştirir.</summary>
    public static int OsBuild { get; set; } = Environment.OSVersion.Version.Build;

    public static bool UsesDepth => KoyWindowGraphite.UsesDepth(OsBuild) && !SystemParameters.HighContrast;

    private static readonly string[] Keys =
    [
        "KoyBgWindow", "KoyBgShell", "KoyBgRow", "KoyBgControl", "KoyBgSegment", "KoyBgHover", "KoyBgActive",
        "KoyBgNavHover", "KoyBgNavActive", "KoyBorderHairline", "KoyBorderShell", "KoyBorderStrong", "KoyTextPrimary",
        "KoyTextSecondary", "KoyTextMuted", "KoyTextDisabled", "KoyToggleTrackOff", "KoyToggleKnobOff", "KoyRadiusRow",
        "KoyRadiusControl", "KoyRadiusSmall", "KoyDangerText", "KoyGraphiteRaised", "KoyGraphiteWell",
        "KoyGraphiteEdgeLight", "KoyGraphiteEdgeShadow", "KoyGraphiteTile",
    ];

    /// <summary>Şu anki tema ve malzemeye göre renkleri pencereye yazar (tema değişince yeniden çağrılır).</summary>
    public static void Apply(FrameworkElement window)
    {
        if (SystemParameters.HighContrast)
        {
            Remove(window);
            return;
        }

        var settings = ThemeManager.LastSettings;
        var dark = ThemeManager.Current == ResolvedTheme.Dark;
        var depth = UsesDepth;
        var p = KoyWindowGraphite.Palette(dark, depth);
        var level = settings is null ? MaterialLevel.Solid : MaterialState.ForWindow(settings, ThemeManager.Current);
        var surfaceAlpha = MaterialSetting.SurfaceAlpha(level);
        var tileAlpha = KoyWindowGraphite.TileAlpha(level);
        var radii = KoyWindowGraphite.Radii(CornerSetting.Resolve(settings?.Appearance.CornerRadius ?? CornerSetting.StandardValue));

        var r = window.Resources;
        r["KoyBgWindow"] = Solid(p.Island, surfaceAlpha);
        r["KoyBgShell"] = Solid(p.Shell, surfaceAlpha);
        r["KoyBgRow"] = Solid(p.Tile, tileAlpha);
        r["KoyGraphiteTile"] = Solid(p.Tile, tileAlpha);
        r["KoyBgControl"] = Solid(p.Raised);
        r["KoyGraphiteRaised"] = Solid(p.Raised);
        r["KoyBgSegment"] = Solid(p.Well);
        r["KoyGraphiteWell"] = Solid(p.Well);
        r["KoyBgHover"] = Solid(p.Hover);
        r["KoyBgActive"] = Solid(p.Raised);
        r["KoyBgNavHover"] = Solid(p.Tile);
        r["KoyBgNavActive"] = Solid(p.Raised);
        r["KoyBorderShell"] = Solid(p.ShellBorder);
        r["KoyBorderStrong"] = Solid(p.Raised);
        r["KoyTextPrimary"] = Solid(p.Text);
        r["KoyTextSecondary"] = Solid(p.TextSecondary);
        r["KoyTextMuted"] = Solid(p.TextMuted);
        r["KoyTextDisabled"] = Solid(p.TextDisabled);
        r["KoyToggleTrackOff"] = Solid(p.ToggleOff);
        r["KoyToggleKnobOff"] = Solid(p.Knob);
        r["KoyDangerText"] = Solid(p.Danger);
        r["KoyGraphiteEdgeLight"] = Solid(p.EdgeLight);
        r["KoyGraphiteEdgeShadow"] = Solid(p.EdgeShadow);
        r["KoyRadiusRow"] = new CornerRadius(radii.Row);
        r["KoyRadiusControl"] = new CornerRadius(radii.Control);
        r["KoyRadiusSmall"] = new CornerRadius(radii.Small);

        // Satır kenarlığı karonun kabarıklığını verir: üstte 1 px ışık, altta gölge çizgisi, yanlar sönük (bulanıklık yok).
        // Windows 10'da tek renk ince çizgi.
        r["KoyBorderHairline"] = depth ? EdgeBrush(p.EdgeLight, p.EdgeShadow) : Solid(p.Hairline);
    }

    /// <summary>Pencereye yazılan bütün Grafit anahtarlarını siler.</summary>
    public static void Remove(FrameworkElement window)
    {
        foreach (var key in Keys)
            window.Resources.Remove(key);
    }

    /// <summary>Kabarık yüzeyin kenarı: dikey gradyan, üst piksel ışık, alt piksel gölge, arası saydam.</summary>
    public static Brush EdgeBrush(string light, string shadow)
    {
        var l = Parse(light);
        var s = Parse(shadow);
        var brush = new LinearGradientBrush(
            new GradientStopCollection
            {
                new(l, 0), new(Color.FromArgb(0, l.R, l.G, l.B), 0.18),
                new(Color.FromArgb(0, s.R, s.G, s.B), 0.82), new(s, 1),
            },
            new Point(0, 0), new Point(0, 1));
        brush.Freeze();
        return brush;
    }

    public static SolidColorBrush Solid(string hex, byte? alpha = null)
    {
        var c = Parse(hex);
        if (alpha is { } a && c.A == 0xFF)
            c.A = a;
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
