using Koy.Core.Settings;

namespace Koy.Core.Dock.SystemArea;

/// <summary>Windows 11 "Görev çubuğu hizalaması": Orta (varsayılan) ya da Sol. Windows'ta Sağ yoktur.</summary>
public enum TaskbarAlignment
{
    Center,
    Left
}

/// <summary>
/// Tam genişlik dock'un bütün düzen kararı (Windows 11 görev çubuğu gibi): sol ve orta bölüm ile sağ uçtaki sistem alanı.
/// Kapsül ve dikey kenar bu düzene girmez (<see cref="IsActive"/> yanlış).
/// </summary>
public readonly record struct TaskbarLayoutDecision(
    bool IsActive,
    TaskbarAlignment Alignment,
    bool ShowStart,
    DockSystemAreaLayout SystemArea);

/// <summary>
/// Tam genişlik dock'un Windows 11 görev çubuğu düzeni (saf mantık): bölüm sırası, hizaya göre yerleşim, ölçüler ve
/// Windows'ta bulunmayan Koy özelliklerinin kapatılması. Hizalama mevcut "simge hizası" ayarından gelir (Sol = Sol, Orta ve
/// Sağ = Orta). Windows 11'in Ara, Görev görünümü ve Pencere öğeleri düğmeleri çizilmez (0.3.2'den beri Grafit şerit).
/// Kapsül değişmez.
/// </summary>
public static class TaskbarLayout
{
    /// <summary>Windows 11 uygulama simgesi (DIP).</summary>
    public const double IconSizeDip = 24.0;

    /// <summary>Uygulama yuvası (DIP): simge, kutu ve aralık birlikte. Kutu <see cref="DockFitMath.ItemSizeFor"/>, kalanı aralıktır.</summary>
    public const double SlotDip = 44.0;

    public static TaskbarAlignment EffectiveAlignment(DockIconAlignment alignment) =>
        alignment == DockIconAlignment.Left ? TaskbarAlignment.Left : TaskbarAlignment.Center;

    /// <param name="isFullWidth">Dock tam genişlik stilinde.</param>
    /// <param name="isVertical">Dock sol ya da sağ kenarda.</param>
    /// <param name="alignment">Ayardaki simge hizası.</param>
    /// <param name="hasTray">Koy'un tepsi penceresi çalışıyor.</param>
    /// <param name="hasBattery">Makinede pil var.</param>
    /// <param name="showDesktopCorner">Windows'un "Masaüstünü göstermek için görev çubuğunun en köşesini seç" ayarı.</param>
    public static TaskbarLayoutDecision Resolve(
        bool isFullWidth, bool isVertical, DockIconAlignment alignment, bool hasTray, bool hasBattery, bool showDesktopCorner = true)
    {
        if (!isFullWidth || isVertical)
            return default;

        return new TaskbarLayoutDecision(
            IsActive: true,
            Alignment: EffectiveAlignment(alignment),
            ShowStart: true,
            SystemArea: DockSystemArea.Resolve(true, false, hasTray, hasBattery, showDesktopCorner));
    }

    /// <summary>
    /// Windows 11 görev çubuğunda olmayan ya da farklı davranan Koy ayarlarının tam genişlikte sabitlenmiş hâli: simge 24 px
    /// ve 44 DIP yuva, büyütme yok, Windows Başlat simgesi, İndirilenler ve Son kullanılanlar yok, düğmeler her zaman birleşik,
    /// sol tık Windows davranışı, hizalama Orta/Sol. Bunlar <see cref="DockSettingsMatrix"/>'te "yalnız kapsül" ayarlardır
    /// (ayarlar sayfasında tam genişlikte görünmez). Kullanıcı ayarı değişmez (yeni bir kopya döner).
    /// </summary>
    public static DockSettings ApplyWindowsStyle(DockSettings dock) => dock with
    {
        // Windows görev çubuğunun uzunluk ayarı yok: her zaman ekran genişliği.
        LengthPercent = DockLayoutLimits.MaxLengthPercent,
        IconSize = IconSizeDip,
        IconSpacingDip = SlotDip - DockFitMath.ItemSizeFor(IconSizeDip),
        HoverMagnify = false,
        ShowStartButton = true,
        StartIcon = DockStartIcon.Windows,
        ShowFolders = false,
        ShowRecents = false,
        // "Görev çubuğu düğmelerini birleştir ve etiketleri gizle": yalnız "Her zaman" uygulanır, seçenek gösterilmez.
        GroupingMode = DockGroupingMode.Always,
        LeftClickAction = DockLeftClickAction.MinimizeIfActive,
        IconAlignment = EffectiveAlignment(dock.IconAlignment) == TaskbarAlignment.Left ? DockIconAlignment.Left : DockIconAlignment.Center,
        StartIconPath = "",
        // Windows çubuğu ekran kenarına yapışık; iç boşluk yok.
        EdgeOffsetDip = 0,
        InnerPaddingDip = PinnedDefaults.InnerPaddingDip,
        // Windows görev çubuğu tam genişlikte hep gizli: tepsi simgeleri dock'ta kalmalı (kapatılırsa erişim kaybolurdu).
        ShowTray = true,
        SmallTray = PinnedDefaults.SmallTray,
        // Otomatik gizlemede Windows gibi: kenara gelince çıkar, ince çizgi yok.
        EdgeReveal = PinnedDefaults.EdgeReveal,
        RevealTrigger = PinnedDefaults.RevealTrigger,
        RevealDelayMs = PinnedDefaults.RevealDelayMs,
        HiddenEdgeLine = PinnedDefaults.HiddenEdgeLine,
        DodgeDelayMs = PinnedDefaults.DodgeDelayMs,
        // Rozet Windows'taki gibi sayı.
        BadgeStyle = PinnedDefaults.BadgeStyle,
    };

    private static readonly DockSettings PinnedDefaults = new();

    /// <summary>
    /// Dock'un çalışma anında uygulanan ayarları. Tam genişlikte (klasik yatay, dikey ya da 0.3 Grafit şerit) ayarlar
    /// sayfasında gizlenen her "yalnız kapsül" ayar <see cref="ApplyWindowsStyle"/> ile sabitlenir: gizli bir satırın değeri
    /// sızarsa kullanıcı onu ne görür ne düzeltebilir. Kapsülde kullanıcının ayarı aynen döner.
    /// </summary>
    public static DockSettings Effective(DockSettings dock) =>
        dock.Style == DockStyleMode.FullWidth ? ApplyWindowsStyle(dock) : dock;
}
