namespace Koy.Core.Appearance;

/// <summary>0.3 Koy penceresinin kenar menüsündeki altı sayfa (sıra: menüdeki sıra).</summary>
public enum KoyGraphitePage
{
    General,
    Notch,
    Dock,
    Appearance,
    DisplaysShortcuts,
    About
}

/// <summary>
/// Bugünkü (0.2) Koy penceresi sayfalarının dizinleri. Sayfalar <c>KoyWindow.PagesHost</c> içinde bu sırada durur;
/// arama, sıfırlama ve "yalnız değişenler" bu dizinlere bağlıdır, 0.3 düzeni dizinleri değiştirmez, yalnız gruplar.
/// </summary>
public static class KoyWindowPageIndex
{
    public const int General = 0;
    public const int Notch = 1;
    public const int Dock = 2;
    public const int Displays = 3;
    public const int Appearance = 4;
    public const int Shortcuts = 5;
    public const int Dictation = 6;
    public const int Performance = 7;
    public const int About = 8;
    public const int Advanced = 9;
    public const int Extensions = 10;
    public const int Count = 11;
}

/// <summary>Grafit rengi (hex, #AARRGGBB ya da #RRGGBB); App WPF fırçasına çevirir.</summary>
public sealed record KoyGraphitePalette(
    string Island,
    string Shell,
    string Tile,
    string Raised,
    string Well,
    string Hover,
    string ShellBorder,
    string Hairline,
    string EdgeLight,
    string EdgeShadow,
    string Text,
    string TextSecondary,
    string TextMuted,
    string TextDisabled,
    string ToggleOff,
    string Knob,
    string Danger);

/// <summary>Grafit'te Koy penceresinin köşeleri (DIP): satır karosu, denetim, küçük parça.</summary>
public readonly record struct KoyGraphiteRadii(double Row, double Control, double Small);

/// <summary>
/// 0.3 "Grafit Ada" Koy penceresi (ayar bayrağı <c>AppearanceSettings.GraphiteWindow</c>, varsayılan kapalı) kararları:
/// 6 sayfanın bugünkü 11 sayfayla eşlemesi (Burhan, 2026-11-29), renkler, köşeler, yay süreleri ve kare sınırı.
/// Bayrak kapalıyken hiçbir değer kullanılmaz; bugünkü pencere aynen çalışır.
/// Kaynak: docs/design/source-03/KoyGenel, KoyCentik, KoyDock, KoyGorunum, KoyEkranlarKisayollar (PR #225).
/// </summary>
public static class KoyWindowGraphite
{
    /// <summary>Kenar menüsünün sırası.</summary>
    public static IReadOnlyList<KoyGraphitePage> Order { get; } =
    [
        KoyGraphitePage.General, KoyGraphitePage.Notch, KoyGraphitePage.Dock, KoyGraphitePage.Appearance,
        KoyGraphitePage.DisplaysShortcuts, KoyGraphitePage.About
    ];

    // Hiçbir eski sayfa düşmez (test): Genel + Performans, Görünüm + mağaza, Ekranlar + Kısayollar + Dikte,
    // Hakkında + geliştirici kipinin Gelişmiş listesi.
    private static readonly int[][] SectionTable =
    [
        [KoyWindowPageIndex.General, KoyWindowPageIndex.Performance],
        [KoyWindowPageIndex.Notch],
        [KoyWindowPageIndex.Dock],
        [KoyWindowPageIndex.Appearance, KoyWindowPageIndex.Extensions],
        [KoyWindowPageIndex.Displays, KoyWindowPageIndex.Shortcuts, KoyWindowPageIndex.Dictation],
        [KoyWindowPageIndex.About, KoyWindowPageIndex.Advanced],
    ];

    /// <summary>Sayfada alt alta duran eski sayfalar (ilki sayfanın asıl bölümü).</summary>
    public static IReadOnlyList<int> Sections(KoyGraphitePage page) => SectionTable[(int)page];

    /// <summary>Sayfaya gidilince seçilen eski dizin (sıfırlama düğmesi ve alt sekmeler buna bakar).</summary>
    public static int PrimaryIndex(KoyGraphitePage page) => SectionTable[(int)page][0];

    /// <summary>Eski sayfanın 0.3'te bulunduğu sayfa. Bilinmeyen dizin Genel'e düşer.</summary>
    public static KoyGraphitePage PageOf(int classicIndex)
    {
        for (var i = 0; i < SectionTable.Length; i++)
        {
            if (Array.IndexOf(SectionTable[i], classicIndex) >= 0)
                return (KoyGraphitePage)i;
        }

        return KoyGraphitePage.General;
    }

    /// <summary>
    /// Eski sayfa şu an görünür mü. Gelişmiş listesi (geliştirici kipi) yalnız kip açıkken ve Hakkında'daki açılır
    /// bölümü açık (ya da açılıp kapanıyor) iken yer kaplar.
    /// </summary>
    public static bool IsSectionVisible(int classicIndex, KoyGraphitePage selected, bool developerMode, bool advancedListShown)
    {
        if (PageOf(classicIndex) != selected)
            return false;
        return classicIndex != KoyWindowPageIndex.Advanced || developerMode && advancedListShown;
    }

    /// <summary>Alt sekmeleri (Davranış, Görseller…) sayfanın açılır "Gelişmiş" bölümüne taşınan eski sayfalar.</summary>
    public static bool MovesSubTabsToAdvanced(int classicIndex) =>
        classicIndex is KoyWindowPageIndex.General or KoyWindowPageIndex.Notch or KoyWindowPageIndex.Dock or KoyWindowPageIndex.Appearance;

    /// <summary>Üstünde canlı önizleme ve küçük resimli seçenek kartları olan sayfalar.</summary>
    public static bool HasLivePreview(KoyGraphitePage page) =>
        page is KoyGraphitePage.Notch or KoyGraphitePage.Dock or KoyGraphitePage.Appearance;

    /// <summary>
    /// Arama sonucunun sayfa rozeti: 0.3 sayfası ve satır açılır bölümdeyse "› Gelişmiş". Gelişmiş listesi (geliştirici
    /// kipi) Hakkında'nın açılır bölümüdür.
    /// </summary>
    public static (KoyGraphitePage Page, bool InAdvanced) Badge(int classicIndex, bool insideAdvancedSection) =>
        (PageOf(classicIndex), insideAdvancedSection || classicIndex == KoyWindowPageIndex.Advanced);

    // ---- Ölçüler ----

    /// <summary>Kenar menüsünün genişliği (DIP); tasarımda 228, bugünkü 208.</summary>
    public const double SidebarWidth = 228;

    /// <summary>Gelişmiş bölümü açılırken içeriğin yukarıdan kayma mesafesi (DIP).</summary>
    public const double AdvancedRise = 8;

    /// <summary>Anahtar düğmesinin yolu (DIP): bugünkü şablonla aynı (3 → 21).</summary>
    public const double KnobTravel = 18;

    /// <summary>
    /// Anahtar kayması sırasındaki yatay sıkışma/uzama oranı (progress 0..1): başta hafif uzar (1.12), hedefe varırken
    /// sıkışır (0.96), durunca tam 1.0 olur (yalnız WPF ScaleTransform.ScaleX, shader yok).
    /// </summary>
    public static double KnobScaleX(double progress)
    {
        var p = Math.Clamp(progress, 0, 1);
        if (p >= 1)
            return 1.0;
        return p < 0.65
            ? 1.12 + (0.96 - 1.12) * (p / 0.65)
            : 0.96 + (1.0 - 0.96) * ((p - 0.65) / 0.35);
    }

    // ---- Hareket ----

    /// <summary>Gelişmiş bölümünün açılışı (sn); tasarımdaki 240 ms.</summary>
    public const double AdvancedOpenSeconds = 0.24;

    /// <summary>Gelişmiş bölümünün kapanışı (sn); tasarımdaki 180 ms.</summary>
    public const double AdvancedCloseSeconds = 0.18;

    /// <summary>Anahtar düğmesinin kayması (sn); tasarımdaki 210 ms.</summary>
    public const double ToggleSeconds = 0.21;

    /// <summary>Önizlemedeki şekil değişimi (mini çentik genişliği, dock biçimi) (sn).</summary>
    public const double PreviewSeconds = 0.32;

    /// <summary>Birim ilerlemenin (0..1) durma eşiği: %0,5 fark gözle görünmez.</summary>
    public const double UnitRestThreshold = 0.005;

    /// <summary>Animasyonda en çok kare hızı; çentik ve dock ile aynı (yazılımla çizimde maliyet kare sayısıyla orantılı).</summary>
    public const int MaxFramesPerSecond = 60;

    /// <summary>Kare sınırının alt eşiği (sn): yenileme zamanlaması titrese de 60 Hz ekranda kare atlanmasın.</summary>
    public static double MinFrameInterval => 1.0 / MaxFramesPerSecond - 0.002;

    /// <summary>
    /// Kritik sönümlü yayın (kütle 1, sönüm 2·√k, geri sekme yok) <paramref name="seconds"/> sürede hedefin
    /// <paramref name="relativeThreshold"/> kadar yakınına inmesi için sertliği. Durma süresi ωt'nin
    /// (1 + ωt)·e^(−ωt) = eşik denkleminden gelir; k = ω².
    /// </summary>
    public static double StiffnessFor(double seconds, double relativeThreshold = UnitRestThreshold)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seconds);
        if (relativeThreshold is <= 0 or >= 1)
            throw new ArgumentOutOfRangeException(nameof(relativeThreshold));

        // Newton: f(u) = ln(1+u) − u − ln(eşik); u ≥ 1'de f azalan ve dışbükey, birkaç adımda oturur.
        var target = Math.Log(relativeThreshold);
        var u = 5.0;
        for (var i = 0; i < 30; i++)
        {
            var f = Math.Log(1 + u) - u - target;
            var df = 1 / (1 + u) - 1;
            var next = u - f / df;
            if (Math.Abs(next - u) < 1e-9)
                break;
            u = next;
        }

        var omega = u / seconds;
        return omega * omega;
    }

    /// <summary>
    /// Kritik sönümlü yayın hız eşiği (birim/sn): konum eşiğine inildiği anda hız ω·x0·u·e^(−u) olur; ω·eşik bundan
    /// büyüktür, böylece yay süresi dolunca hız yüzünden fazladan kare çizilmez.
    /// </summary>
    public static double VelocityThresholdFor(double stiffness, double restThreshold) => Math.Sqrt(stiffness) * restThreshold;

    /// <summary>Windows 11'de (22000+) karo ışığı ve gölge çizgisi; Windows 10'da düz renk.</summary>
    public static bool UsesDepth(int osBuild) => osBuild >= 22000;

    /// <summary>
    /// Önizlemede gösterilen seçenek: üzerine gelinen (ya da klavyeyle odaklanan) kart varsa o, yoksa seçili değer.
    /// Seçim yapılmadan önizleme değişir, fare ayrılınca seçili değere döner.
    /// </summary>
    public static T Shown<T>(T selected, T? hovered) where T : struct => hovered ?? selected;

    // ---- Renk ----

    /// <summary>
    /// Koy penceresinin Grafit renkleri. Koyu: tasarımın değerleri (ada #131214, kenar menü #111012, karo #1C1B1E,
    /// kabarık #2A2729, oyuk #0E0D0F, metin #F5F4F2 / #ACA8A2). Açık tema tasarımda yok: aynı katman sırası açık tonlarla
    /// türetildi (karo en açık, oyuk en koyu). <paramref name="depth"/> kapalıysa (Windows 10) ışık ve gölge çizgisi yok,
    /// kenar düz tek renk.
    /// </summary>
    public static KoyGraphitePalette Palette(bool dark, bool depth)
    {
        if (dark)
        {
            return new KoyGraphitePalette(
                Island: "#131214",
                Shell: "#111012",
                Tile: "#1C1B1E",
                Raised: "#2A2729",
                Well: "#0E0D0F",
                Hover: "#242226",
                ShellBorder: "#1F1E21",
                Hairline: depth ? "#00000000" : "#2A282B",
                EdgeLight: depth ? "#1AFFFFFF" : "#2A282B",
                EdgeShadow: depth ? "#80000000" : "#2A282B",
                Text: "#F5F4F2",
                TextSecondary: "#ACA8A2",
                TextMuted: "#8E8A85",
                TextDisabled: "#5C5955",
                ToggleOff: "#2A2729",
                Knob: "#F5F4F2",
                Danger: "#FB7185");
        }

        return new KoyGraphitePalette(
            Island: "#F2F1EF",
            Shell: "#ECEBE8",
            Tile: "#FBFAF9",
            Raised: "#FFFFFF",
            Well: "#E2E0DD",
            Hover: "#E9E7E4",
            ShellBorder: "#DEDCD8",
            Hairline: depth ? "#00000000" : "#D6D3CF",
            EdgeLight: depth ? "#E6FFFFFF" : "#D6D3CF",
            EdgeShadow: depth ? "#24000000" : "#D6D3CF",
            Text: "#1C1B1E",
            TextSecondary: "#5E5A55",
            TextMuted: "#66625D",
            TextDisabled: "#A8A49F",
            ToggleOff: "#D9D6D2",
            Knob: "#FFFFFF",
            Danger: "#BE123C");
    }

    /// <summary>
    /// Saydam malzemede (Buzlu / Cam) karoların opaklığı: ada pencere tonuyla birlikte akriliğe açılır, karolar daha opak
    /// kalır ki kabarık katman okunur dursun. Katı'da tam opak.
    /// </summary>
    public static byte TileAlpha(MaterialLevel level) => level switch
    {
        MaterialLevel.Frosted => 0xF0,
        MaterialLevel.Glass => 0xE0,
        _ => 0xFF
    };

    /// <summary>
    /// Grafit'te köşeler: Standart tasarımın değerleri (satır 12, denetim 10); küçük parça (onay kutusu, segment düğmesi) 5:
    /// 20 px onay kutusu daha büyük köşede daireye döner ve seçim düğmesine benzer. Keskin ve Yuvarlak buna göre.
    /// </summary>
    public static KoyGraphiteRadii Radii(CornerStyle style) => style switch
    {
        CornerStyle.Sharp => new KoyGraphiteRadii(6, 5, 3),
        CornerStyle.Round => new KoyGraphiteRadii(16, 12, 7),
        _ => new KoyGraphiteRadii(12, 10, 5)
    };
}
