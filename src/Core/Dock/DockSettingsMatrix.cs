using Koy.Core.Settings;

namespace Koy.Core.Dock;

/// <summary>Bir dock ayarının hangi stilde geçerli olduğu.</summary>
public enum DockSettingScope
{
    /// <summary>Yalnız Koy'un yüzen kapsülünde anlamlı; tam genişlikte (Windows görev çubuğu gibi) görünmez.</summary>
    CapsuleOnly,

    /// <summary>Yalnız tam genişlikte (Windows 11 "Görev çubuğu davranışları/öğeleri") anlamlı; kapsülde görünmez.</summary>
    FullWidthOnly,

    /// <summary>İki stilde de geçerli.</summary>
    Both,

    /// <summary>Hiçbir stilde gösterilmez (alan uyumluluk için dosyada kalır). Ör. uzunluk: Windows çubuğu hep ekran genişliğinde, kapsülde etkisizdi.</summary>
    Never
}

/// <summary>
/// Her dock ayarı için hangi stilde geçerli olduğu (saf, testli; tek kaynak). Anahtar <see cref="DockSettings"/> özellik adıdır.
/// Ayarlar sayfası seçili stilde geçersiz satırları gizler (gri bırakmaz). Tam genişlikte
/// <see cref="SystemArea.TaskbarLayout.ApplyWindowsStyle"/> ile sabitlenen her ayar burada "yalnız kapsül"dür; test bu tutarlılığı denetler.
/// </summary>
public static class DockSettingsMatrix
{
    private static readonly Dictionary<string, DockSettingScope> Scopes = new(StringComparer.Ordinal)
    {
        // İki stilde de
        [nameof(DockSettings.Enabled)] = DockSettingScope.Both,
        [nameof(DockSettings.HideWindowsTaskbar)] = DockSettingScope.Both,
        [nameof(DockSettings.Edge)] = DockSettingScope.Both,
        [nameof(DockSettings.Style)] = DockSettingScope.Both,
        [nameof(DockSettings.Visibility)] = DockSettingScope.Both,
        [nameof(DockSettings.HideInFullscreen)] = DockSettingScope.Both,
        [nameof(DockSettings.ShowBadges)] = DockSettingScope.Both,
        [nameof(DockSettings.ThumbnailPreview)] = DockSettingScope.Both,
        [nameof(DockSettings.ThumbnailDelayMs)] = DockSettingScope.Both,
        [nameof(DockSettings.MiddleClickAction)] = DockSettingScope.Both,
        [nameof(DockSettings.WindowMonitorScope)] = DockSettingScope.Both,
        [nameof(DockSettings.NewTrayIconVisibility)] = DockSettingScope.Both,
        [nameof(DockSettings.TrayAppVisibility)] = DockSettingScope.Both,
        [nameof(DockSettings.GraphiteTiles)] = DockSettingScope.Both,

        // Yalnız tam genişlik: Windows 11 görev çubuğu ayarları
        [nameof(DockSettings.IconAlignment)] = DockSettingScope.FullWidthOnly,
        [nameof(DockSettings.TaskbarSearch)] = DockSettingScope.FullWidthOnly,
        [nameof(DockSettings.TaskbarShowTaskView)] = DockSettingScope.FullWidthOnly,
        [nameof(DockSettings.TaskbarShowWidgets)] = DockSettingScope.FullWidthOnly,
        [nameof(DockSettings.TaskbarShowFlashing)] = DockSettingScope.FullWidthOnly,
        [nameof(DockSettings.TaskbarClockSeconds)] = DockSettingScope.FullWidthOnly,
        [nameof(DockSettings.TaskbarShowDesktopCorner)] = DockSettingScope.FullWidthOnly,

        // Hiçbir stilde: dosyada kalır, arayüzde yok
        [nameof(DockSettings.LengthPercent)] = DockSettingScope.Never,

        // Yalnız kapsül: Koy'a özgü ya da Windows'ta olmayan
        [nameof(DockSettings.EdgeOffsetDip)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.InnerPaddingDip)] = DockSettingScope.CapsuleOnly,     // tam genişlikte etkisizdi
        [nameof(DockSettings.IconSpacingDip)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.IconSize)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.HoverMagnify)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.Proximity)] = DockSettingScope.CapsuleOnly,           // tam genişlikte "otomatik gizle" anahtarı gösterilir
        [nameof(DockSettings.EdgeReveal)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.RevealTrigger)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.RevealDelayMs)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.HiddenEdgeLine)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.DodgeDelayMs)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.ShowStartButton)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.StartIcon)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.StartIconPath)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.ShowFolders)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.ShowRecents)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.ShowTray)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.SmallTray)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.IndicatorStyle)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.IndicatorColor)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.IndicatorCustomColor)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.IndicatorOnePerWindow)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.BadgeColor)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.BadgeCustomColor)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.BadgeCorner)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.BadgeStyle)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.GroupingMode)] = DockSettingScope.CapsuleOnly,        // tam genişlikte hep "Her zaman"
        [nameof(DockSettings.LeftClickAction)] = DockSettingScope.CapsuleOnly,
        [nameof(DockSettings.LabelMode)] = DockSettingScope.CapsuleOnly,
    };

    /// <summary>Bilinen bütün ayar adları.</summary>
    public static IReadOnlyCollection<string> Keys => Scopes.Keys;

    /// <summary>Ayarın kapsamı; bilinmeyen ad "iki stilde de" sayılır (yeni ayar sessizce gizlenmesin; test eksik adı yakalar).</summary>
    public static DockSettingScope ScopeOf(string setting) =>
        Scopes.TryGetValue(setting, out var scope) ? scope : DockSettingScope.Both;

    /// <summary>Ayar bu stilde geçerli mi (ayar sayfası yalnız geçerli satırları gösterir).</summary>
    public static bool IsApplicable(string setting, DockStyleMode style) => ScopeOf(setting) switch
    {
        DockSettingScope.Both => true,
        DockSettingScope.FullWidthOnly => style == DockStyleMode.FullWidth,
        DockSettingScope.Never => false,
        _ => style != DockStyleMode.FullWidth
    };

    // 0.3 Grafit dock kendi göstergesini (nokta → çizgi), kabarık etiketini ve rozet yerini çizer; bunlar orada etkisiz.
    private static readonly HashSet<string> GraphiteReplaces = new(StringComparer.Ordinal)
    {
        nameof(DockSettings.IndicatorStyle), nameof(DockSettings.IndicatorColor), nameof(DockSettings.IndicatorCustomColor),
        nameof(DockSettings.IndicatorOnePerWindow), nameof(DockSettings.LabelMode),
        nameof(DockSettings.BadgeCorner), nameof(DockSettings.BadgeColor), nameof(DockSettings.BadgeCustomColor),
    };

    // Klasik Windows 11 görev çubuğunun sol/orta öğeleri (Ara, Görev görünümü, Pencere öğeleri): yalnız klasik yatay tam genişlikte.
    private static readonly HashSet<string> ClassicTaskbarItems = new(StringComparer.Ordinal)
    {
        nameof(DockSettings.TaskbarSearch), nameof(DockSettings.TaskbarShowTaskView), nameof(DockSettings.TaskbarShowWidgets),
    };

    // Sağ sistem alanı öğeleri (saat saniyesi, masaüstü köşesi): yatay tam genişlikte hem 0.3 Grafit'te hem klasikte çizilir.
    private static readonly HashSet<string> SystemAreaItems = new(StringComparer.Ordinal)
    {
        nameof(DockSettings.TaskbarClockSeconds), nameof(DockSettings.TaskbarShowDesktopCorner),
    };

    /// <summary>
    /// Sağ sistem alanı (taşma oku, görünür tepsi simgeleri, Wi-Fi/ses/pil, saat/tarih, bildirim zili, masaüstü köşesi)
    /// çizilir mi: yatay tam genişlikte (hem 0.3 Grafit hem klasik). Dikey kenarda sistem alanı yoktur.
    /// </summary>
    public static bool HasSystemArea(DockSettings dock) =>
        dock.Style == DockStyleMode.FullWidth && dock.Edge is not (DockEdge.Left or DockEdge.Right);

    /// <summary>
    /// Klasik Windows 11 sol/orta görev çubuğu öğeleri (Ara, Görev görünümü, pencere öğeleri) çizilir mi:
    /// yalnız klasik yatay tam genişlikte (0.3 Grafit şeridin solunda Başlat + müzik durur).
    /// </summary>
    public static bool HasWindowsSystemArea(DockSettings dock) =>
        HasSystemArea(dock) && !DockGraphite.Applies(dock);

    /// <summary>
    /// Ayar bu dock'ta (stil, kenar ve 0.3 tasarımıyla birlikte) geçerli mi. Ayarlar sayfası yalnız geçerli satırları gösterir;
    /// stile göre karar <see cref="IsApplicable(string, DockStyleMode)"/>, üstüne Grafit'in yerine çizdikleri ve sistem alanı.
    /// </summary>
    public static bool IsApplicable(string setting, DockSettings dock)
    {
        if (!IsApplicable(setting, dock.Style))
            return false;
        if (DockGraphite.Applies(dock) && GraphiteReplaces.Contains(setting))
            return false;
        // Grup karoları yalnız Grafit'te; dikey tam genişlik bugünkü çubukla çizilir.
        if (!DockGraphite.Applies(dock) && setting == nameof(DockSettings.GraphiteTiles))
            return false;
        if (dock.Style == DockStyleMode.FullWidth && ClassicTaskbarItems.Contains(setting) && !HasWindowsSystemArea(dock))
            return false;
        if (dock.Style == DockStyleMode.FullWidth && SystemAreaItems.Contains(setting) && !HasSystemArea(dock))
            return false;
        return true;
    }
}
