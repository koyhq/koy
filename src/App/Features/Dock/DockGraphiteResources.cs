using System.Windows;
using System.Windows.Media;

namespace Koy.App.Features.Dock;

/// <summary>
/// 0.3 Grafit Ada dock renkleri. Grafit çizilirken dock penceresinin kendi kaynaklarına yazılır: Grafit görünümlerinin
/// <c>KoyDockGraphite*</c> adları ve ortak parçaların (klasör, ek öğe, tepsi) kullandığı birkaç <c>KoyDock*</c> adı burada
/// gölgelenir; uygulama geneli (tema, çentik, Koy penceresi) değişmez. Dikey tam genişlikte (bugünkü çubuk) yazılanlar
/// silinir, hiçbir şey eklenmez. Yüksek karşıtlıkta renkler yazılmaz (sistem renkleri kalır).
/// Kaynak: docs/design/source-03/DockKarolu (ada #131214, karo #1C1B1E, kabarık #2A2729).
/// </summary>
public static class DockGraphiteResources
{
    /// <summary>Windows sürümü (derinlik kararı için). UiSnapshots Windows 10 düz görünümünü çizmek için değiştirir.</summary>
    public static int OsBuild { get; set; } = Environment.OSVersion.Version.Build;

    public static readonly Color Island = Color.FromRgb(0x13, 0x12, 0x14);
    public static readonly Color Tile = Color.FromRgb(0x1C, 0x1B, 0x1E);
    public static readonly Color Raised = Color.FromRgb(0x2A, 0x27, 0x29);
    public static readonly Color Text = Color.FromRgb(0xF5, 0xF4, 0xF2);
    public static readonly Color Muted = Color.FromRgb(0xAC, 0xA8, 0xA2);
    public static readonly Color Glyph = Color.FromRgb(0xD6, 0xD3, 0xCF);

    private static readonly string[] Keys =
    [
        "KoyDockGraphiteIsland", "KoyDockGraphiteTile", "KoyDockGraphiteRaised", "KoyDockGraphiteText",
        "KoyDockGraphiteMuted", "KoyDockGraphiteGlyph", "KoyDockGraphiteIdleDot", "KoyDockGraphiteWell",
        "KoyDockGraphiteWellLight", "KoyDockGraphiteBadge", "KoyDockGraphiteBadgeRing", "KoyDockGraphiteCover",
        // Ortak parçalar (klasör karosu, ek öğeler, tepsi ve son kullanılanlar düğmeleri) Grafit tonlarına iner.
        "KoyDockActive", "KoyDockHover", "KoyDockGlyph", "KoyDockClockText", "KoyDockClockSubtext", "KoyDockDivider",
        "KoyDockSeparator", "KoyNotchHover", "KoyNotchPressed", "KoyNotchActive", "KoyNotchTextSecondary",
    ];

    /// <summary>
    /// Grafit renklerini verilen kaynak sözlüğüne yazar (<paramref name="enabled"/> true) ya da önceden yazılanları siler.
    /// <paramref name="tiles"/>: rozet halkası karo (D2) ya da ada (D1) renginde.
    /// </summary>
    public static void Apply(ResourceDictionary r, bool enabled, bool tiles)
    {
        foreach (var key in Keys)
            r.Remove(key);

        if (!enabled || SystemParameters.HighContrast)
            return;

        r["KoyDockGraphiteIsland"] = Solid(Island);
        r["KoyDockGraphiteTile"] = Solid(Tile);
        r["KoyDockGraphiteRaised"] = Solid(Raised);
        r["KoyDockGraphiteText"] = Solid(Text);
        r["KoyDockGraphiteMuted"] = Solid(Muted);
        r["KoyDockGraphiteGlyph"] = Solid(Glyph);
        // Etkin olmayan çalışan uygulamanın noktası: metin rengi %55.
        r["KoyDockGraphiteIdleDot"] = Solid(Color.FromArgb(0x8C, Text.R, Text.G, Text.B));
        // D1 grup ayırıcısı: içe gömük oyuk (koyu çizgi + sağında 1 px ışık).
        r["KoyDockGraphiteWell"] = Solid(Color.FromArgb(0x99, 0, 0, 0));
        r["KoyDockGraphiteWellLight"] = Solid(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
        r["KoyDockGraphiteBadge"] = Solid(Color.FromRgb(0xEF, 0x44, 0x44));
        r["KoyDockGraphiteBadgeRing"] = Solid(tiles ? Tile : Island);
        r["KoyDockGraphiteCover"] = Solid(Raised);

        r["KoyDockActive"] = Solid(Raised);
        r["KoyDockHover"] = Solid(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
        r["KoyDockGlyph"] = Solid(Glyph);
        r["KoyDockClockText"] = Solid(Text);
        r["KoyDockClockSubtext"] = Solid(Muted);
        r["KoyDockDivider"] = Solid(Color.FromArgb(0x99, 0, 0, 0));
        r["KoyDockSeparator"] = Solid(Color.FromArgb(0x99, 0, 0, 0));
        r["KoyNotchHover"] = Solid(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
        r["KoyNotchPressed"] = Solid(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
        r["KoyNotchActive"] = Solid(Color.FromRgb(0x33, 0x30, 0x33));
        r["KoyNotchTextSecondary"] = Solid(Glyph);
    }

    private static SolidColorBrush Solid(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
