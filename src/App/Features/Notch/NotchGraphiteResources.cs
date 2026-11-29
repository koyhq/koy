using System.Windows;
using System.Windows.Media;
using Koy.Core.Notch;

namespace Koy.App.Features.Notch;

/// <summary>
/// 0.3 Grafit Ada renkleri. Bayrak açıkken çentik penceresinin kendi kaynaklarına yazılır: sayfalardaki
/// <c>DynamicResource KoyNotch*</c> başvuruları önce pencereye bakar, uygulama geneli (tema, malzeme tonları, dock)
/// değişmez. Bayrak kapalıyken hiçbir şey yazılmaz. Yüksek karşıtlıkta uygulanmaz (sistem renkleri kalır).
/// Kaynak: docs/design/source-03/GrafitKaro.dc.html (ada #131214, karo #1C1B1E, kabarık #2A2729, oyuk #0E0D0F).
/// </summary>
public static class NotchGraphiteResources
{
    /// <summary>Windows sürümü (derinlik kararı için). UiSnapshots Windows 10 düz görünümünü çizmek için değiştirir.</summary>
    public static int OsBuild { get; set; } = Environment.OSVersion.Version.Build;

    public static readonly Color Island = Color.FromRgb(0x13, 0x12, 0x14);
    public static readonly Color Tile = Color.FromRgb(0x1C, 0x1B, 0x1E);
    public static readonly Color Raised = Color.FromRgb(0x2A, 0x27, 0x29);
    public static readonly Color Well = Color.FromRgb(0x0E, 0x0D, 0x0F);

    // Sayfa kartlarının bütün tonları tek karo rengine iner (sayfa rengi yalnız vurguda).
    private static readonly string[] TileKeys =
    [
        "KoyNotchCard", "KoyNotchMusicCard", "KoyNotchWeatherCard", "KoyNotchFocusCard", "KoyNotchShelfCard",
        "KoyNotchControlCard", "KoyNotchCalendarCard", "KoyNotchClipCard", "KoyNotchSystemCard", "KoyNotchNetCard",
    ];

    // Karo üstündeki küçük kabarık parçalar (düğme, çip, döşeme, simge zemini).
    private static readonly string[] RaisedKeys =
    [
        "KoyNotchChip", "KoyNotchActive", "KoyNotchPressed", "KoyNotchFocusButton", "KoyNotchShelfChip",
        "KoyNotchControlTile", "KoyNotchCalendarChip", "KoyNotchClipChip", "KoyNotchIconBg", "KoyNotchMusicCover",
    ];

    /// <summary>Derinlik (ışık, gölge çizgisi, kapak sızıntısı) bu ortamda çizilsin mi: Windows 11 ve yüksek karşıtlık kapalı.</summary>
    public static bool UsesDepth => NotchGraphite.UsesDepth(OsBuild) && !SystemParameters.HighContrast;

    /// <summary>Grafit görünümünü pencereye uygular: renkler ve kalıtılan <see cref="NotchLook"/> işaretleri.</summary>
    public static void Apply(FrameworkElement root)
    {
        NotchLook.SetIsGraphite(root, true);
        if (SystemParameters.HighContrast)
            return;

        NotchLook.SetDepth(root, UsesDepth);
        var r = root.Resources;
        r["KoyNotchSurface"] = Solid(Island);
        foreach (var key in TileKeys)
            r[key] = Solid(Tile);
        foreach (var key in RaisedKeys)
            r[key] = Solid(Raised);

        // Karolar ince çerçeve yerine ışık ve gölge çizgisiyle ayrılır; Windows 10'da ton farkı yeter.
        r["KoyNotchCardBorder"] = Solid(Colors.Transparent);
        r["KoyNotchTabWell"] = Solid(Well);
        r["KoyNotchRowHover"] = Solid(Color.FromRgb(0x26, 0x24, 0x28));
        r["KoyNotchHover"] = Solid(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));

        // Sıcak griler (tasarımdaki metin tonları).
        r["KoyNotchText"] = Solid(Color.FromRgb(0xF5, 0xF4, 0xF2));
        r["KoyNotchTextMuted"] = Solid(Color.FromRgb(0xAC, 0xA8, 0xA2));
        r["KoyNotchMuted"] = Solid(Color.FromRgb(0xAC, 0xA8, 0xA2));
        r["KoyNotchDim"] = Solid(Color.FromRgb(0x7E, 0x7A, 0x75));
    }

    private static SolidColorBrush Solid(Color c) => NotchLook.Frozen(new SolidColorBrush(c));
}
