using Koy.Core.Dock;
using Koy.Core.Notch;

namespace Koy.Core.Appearance;

/// <summary>Mini çentiğin boştaki içeriği (Çentik sayfasının önizlemesi).</summary>
public enum MiniNotchContent
{
    ClockAndBattery,
    RingClockDay,
    ClockOnly,
    Nothing
}

/// <summary>Kapalı çentik arka planının önizlemedeki tonu.</summary>
public enum MiniNotchTint
{
    None,
    Album,
    Ambient
}

/// <summary>Mini çentiğin şekli (DIP, önizleme ölçeğinde): genişlik, yükseklik, üstten boşluk, üst ve alt köşe.</summary>
public readonly record struct MiniNotchShape(double Width, double Height, double Top, double TopRadius, double BottomRadius);

/// <summary>Mini dock'un altındaki açıklama: o kipte pencere yaklaşınca ne olur.</summary>
public enum MiniDockNote
{
    ReserveSpace,
    DockDown,
    Dodge,
    AlwaysHidden,
    AlwaysFloating,
    FullWidth
}

/// <summary>
/// Mini dock sahnesi: tam genişlik mi, dock görünür mü, kenara yapışık mı, yalnız tutamak mı, örnek pencere dock'un
/// üstünde mi biter.
/// </summary>
public readonly record struct MiniDockScene(bool FullWidth, bool Shown, bool Attached, bool HandleOnly, bool WindowEndsAboveDock, MiniDockNote Note);

/// <summary>Mini masaüstündeki Koy penceresinin görünüşü.</summary>
public readonly record struct MiniDesktopLook(bool Dark, double SurfaceOpacity, double WindowRadius, bool Depth);

/// <summary>
/// 0.3 Koy penceresinin canlı önizlemeleri (Çentik, Dock, Görünüm sayfalarının üstü): üzerine gelinen ya da seçili seçeneğe
/// göre mini çentik, mini dock ve mini masaüstü. Yalnız karar; çizim App'te (<c>Features/Settings/Graphite</c>).
/// </summary>
public static class KoyGraphitePreview
{
    /// <summary>Mini çentiğin yüksekliği (DIP).</summary>
    public const double NotchHeight = 30;

    /// <summary>Yüzen mini çentiğin üst kenardan boşluğu (DIP): gerçek 10 DIP'in önizleme ölçeğindeki karşılığı.</summary>
    public const double NotchFloatingTop = 8;

    /// <summary>Kenara yapışık mini çentiğin alt köşesi (DIP).</summary>
    public const double NotchPinnedRadius = 14;

    /// <summary>
    /// Mini çentiğin şekli. 0.3 çentik bayrağı açıksa biçim her zaman yüzen ada (<see cref="NotchGraphite.EffectiveStyle"/>);
    /// genişlik boştaki içeriğe göre (saat + pil geniş, yalnız saat dar).
    /// </summary>
    public static MiniNotchShape NotchShape(NotchStyleMode style, bool notchGraphite, IdleDisplayMode idle)
    {
        var width = idle switch
        {
            IdleDisplayMode.RingClockDay => 210,
            IdleDisplayMode.ClockOnly => 124,
            IdleDisplayMode.Nothing => 92,
            _ => 196
        };

        return NotchGraphite.EffectiveStyle(style, notchGraphite) == NotchStyleMode.Floating
            ? new MiniNotchShape(width, NotchHeight, NotchFloatingTop, NotchHeight / 2, NotchHeight / 2)
            : new MiniNotchShape(width, NotchHeight, 0, 0, NotchPinnedRadius);
    }

    public static MiniNotchContent NotchContent(IdleDisplayMode idle) => idle switch
    {
        IdleDisplayMode.RingClockDay => MiniNotchContent.RingClockDay,
        IdleDisplayMode.ClockOnly => MiniNotchContent.ClockOnly,
        IdleDisplayMode.Nothing => MiniNotchContent.Nothing,
        _ => MiniNotchContent.ClockAndBattery
    };

    public static MiniNotchTint NotchTint(NotchCollapsedBackground background) => background switch
    {
        NotchCollapsedBackground.AlbumColor => MiniNotchTint.Album,
        NotchCollapsedBackground.Ambient => MiniNotchTint.Ambient,
        _ => MiniNotchTint.None
    };

    /// <summary>
    /// Mini dock sahnesi. Tam genişlik şerit her zaman kenarda durur ve pencere üstünde biter (otomatik gizleme ayrı anahtar);
    /// kapsülde "pencere yaklaşınca" kipi: Yer ayır kenara oturur ve pencere üstünde biter, Aşağı yapış kenara iner ama
    /// pencere boşluğa kadar gelir, Pencereden çekil ve Hep gizli yalnız tutamak bırakır, Hep havada pencerenin üstünde yüzer.
    /// </summary>
    public static MiniDockScene DockScene(DockStyleMode style, DockProximityMode mode)
    {
        if (style == DockStyleMode.FullWidth)
            return new MiniDockScene(FullWidth: true, Shown: true, Attached: true, HandleOnly: false, WindowEndsAboveDock: true, MiniDockNote.FullWidth);

        return mode switch
        {
            DockProximityMode.ReserveSpace => new MiniDockScene(false, true, true, false, true, MiniDockNote.ReserveSpace),
            DockProximityMode.DockDown => new MiniDockScene(false, true, true, false, false, MiniDockNote.DockDown),
            DockProximityMode.Dodge => new MiniDockScene(false, false, false, true, false, MiniDockNote.Dodge),
            DockProximityMode.AlwaysHidden => new MiniDockScene(false, false, false, true, false, MiniDockNote.AlwaysHidden),
            _ => new MiniDockScene(false, true, false, false, false, MiniDockNote.AlwaysFloating)
        };
    }

    /// <summary>
    /// Mini masaüstündeki Koy penceresi: tema (Sistem'de Windows'un uygulama teması), malzemenin pencere opaklığı
    /// (<see cref="MaterialSetting.SurfaceOpacity"/>), köşe (gerçek pencere köşesinin yarısı) ve derinlik (Windows 10'da yok).
    /// </summary>
    public static MiniDesktopLook DesktopLook(AppTheme theme, bool systemDark, MaterialLevel material, CornerStyle corner, bool depth) =>
        new(
            Dark: theme switch { AppTheme.Light => false, AppTheme.Dark => true, _ => systemDark },
            SurfaceOpacity: MaterialSetting.SurfaceOpacity(material),
            WindowRadius: CornerRadii.For(corner).Window / 2,
            Depth: depth);
}
