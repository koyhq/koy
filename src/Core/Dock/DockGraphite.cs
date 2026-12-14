using Koy.Core.Settings;

namespace Koy.Core.Dock;

/// <summary>
/// 0.3 "Grafit Ada" dock görünümü kararları (tek tasarım; yalnız dikey kenardaki tam genişlik bugünkü çubukla çizilir,
/// bkz. <see cref="Applies"/>). Ada #131214, yüzen 60 DIP / alttan 10; tam genişlik 48 DIP. "Grup karoları" açıkken (D2) her grup kabarık #1C1B1E
/// karoda, kapalıyken (D1) simgeler doğrudan adada. Hover: simge 5 DIP yükselir + kabarık etiket; kapalı uygulamaya
/// tıklayınca tek zıplama (540 ms), çalışınca nokta 16 DIP çizgiye uzar; tam genişlikte etkin uygulama adıyla kabarık hap.
/// Bulanıklık ve gölge efekti yok. Tam genişlikte sağda Koy karosu ve sistem alanı (tepsi, ağ/ses/pil, saat).
/// Kaynak: docs/design/source-03/DockKarolu, DockTekAda, DockTamGenislik.
/// </summary>
public static class DockGraphite
{
    /// <summary>Grafit tam genişlik şeridinin kalınlığı (DIP): normal Windows 11 görev çubuğuyla aynı (48 DIP).</summary>
    public const double FullWidthHeightDip = 48;

    /// <summary>
    /// Yüzen adanın kenara dönük 2 DIP payı: altındaki 2 DIP düz gölge çizgisi pencerenin içinde kalır (kırpılmaz). Ada
    /// pencereyle birlikte kenardan 10 DIP uzakta; gölge çizgisi o boşluğa iner.
    /// </summary>
    public const double IslandShadowDip = 2;

    /// <summary>
    /// Yapışık adanın kalınlığı (DIP): "Yer ayır"da ve "Aşağı yapış"ta pencere yaklaşınca Grafit ada küçülmeden (60) kenara
    /// iner, kenar köşeleri düzleşir; büyütülmüş pencere tam adanın üstünde biter, arada boşluk kalmaz (Burhan, 2026-11-29).
    /// Bugünkü kapsül 46'ya incelir. Karolar ve simgeler 60'a göre çizildi, yapışınca ölçü değişmez.
    /// </summary>
    public static double SnappedHeight(DockSettings dock) =>
        Applies(dock) && dock.Style != DockStyleMode.FullWidth ? DockPositionResolver.FloatingHeightDip : DockPositionResolver.SnappedHeightDip;

    /// <summary>Hover'da simgenin ekran ortasına doğru yükselmesi (DIP).</summary>
    public const double HoverLiftDip = 5;

    /// <summary>Tek zıplamanın süresi (sn) ve tepe yüksekliği (DIP); tepe sürenin %42'sinde.</summary>
    public const double BounceSeconds = 0.54;
    public const double BouncePeakDip = 14;
    public const double BouncePeakAt = 0.42;

    /// <summary>Çalışan uygulamanın noktası ve etkin uygulamanın çizgisi (DIP).</summary>
    public const double IndicatorDotWidth = 5;
    public const double IndicatorLineWidth = 16;

    /// <summary>Etkin olmayan çalışan uygulamanın noktası: metin rengi %55.</summary>
    public const double IndicatorIdleOpacity = 0.55;

    /// <summary>Tam genişlikte etkin uygulamanın hapındaki adın en çok genişliği (DIP).</summary>
    public const double ActiveNameMaxWidth = 110;

    /// <summary>Etiketin gecikmesi (sn), solma süresi (sn), yükselme süresi (sn) ve aşağıdan kayma mesafesi (DIP).</summary>
    public const double LabelDelaySeconds = 0.06;
    public const double LabelFadeSeconds = 0.12;
    public const double LabelRiseSeconds = 0.22;
    public const double LabelRiseDip = 4;

    /// <summary>
    /// Simgeden ayrılınca etiketin kapanmadan beklediği süre (sn): bu sürede komşu simgeye geçilirse etiket açık kalır, yalnız
    /// yeri ve metni değişir (açılır pencere her geçişte yıkılıp yeniden kurulmaz, yeniden de solmaz).
    /// </summary>
    public const double LabelSwitchGraceSeconds = 0.08;

    /// <summary>Etiketin simgeden uzaklığı (DIP): yüzen adada karonun dışına, tam genişlikte şeridin dışına çıkar.</summary>
    public const double LabelGapFloatingDip = 18;
    public const double LabelGapFullWidthDip = 12;

    /// <summary>
    /// Yükselme yayı: kritik sönümlü (geri sekmesiz), ~260 ms'de yerine oturur (tasarımdaki 260 ms yavaşlayan geçiş).
    /// ω = √k ≈ 18,2; (1 + ωt)·e^(−ωt) = 0,05 → t ≈ 0,26 sn.
    /// </summary>
    public const double LiftStiffness = 330;

    /// <summary>Gösterge genişliği ve etkin hap yayı: kritik sönümlü, ~380 ms (tasarımdaki 380 ms geçiş).</summary>
    public const double IndicatorStiffness = 156;

    /// <summary>
    /// Animasyonda en az adım hızı: yazılımla çizimde maliyet kare sayısıyla orantılı olduğundan yüksek yenilemeli ekranda
    /// her kare çizilmez, ama adım yenilemenin tam katında atılır (<see cref="Animation.FramePacer"/>; 144 Hz'de 72/sn).
    /// </summary>
    public const int MinFramesPerSecond = 60;

    /// <summary>
    /// Grafit bu ayarda çizilir mi. Tam genişlik şerit tasarımı yalnız yatay kenar için var: dikey kenarda tam genişlik
    /// bugünkü çubukla kalır (yüzen ada dört kenarda da Grafit'tir).
    /// </summary>
    public static bool Applies(DockSettings dock) =>
        !(dock.Style == DockStyleMode.FullWidth && dock.Edge is DockEdge.Left or DockEdge.Right);

    /// <summary>Tam genişlik şeridin kalınlığı (DIP): Grafit şeritte ve dikey çubukta aynı (48).</summary>
    public static double FullWidthHeight(DockSettings dock) =>
        Applies(dock) ? FullWidthHeightDip : DockPositionResolver.FullWidthHeightDip;

    /// <summary>Derinlik (1 px ışık, 2 px gölge çizgisi, kapak sızıntısı) yalnız Windows 11'de (22000+); Windows 10'da düz renk.</summary>
    public static bool UsesDepth(int osBuild) => osBuild >= 22000;

    /// <summary>Yükselme yönü (birim vektör): simge ekranın ortasına doğru çıkar.</summary>
    public static (double X, double Y) LiftDirection(DockEdge edge) => edge switch
    {
        DockEdge.Top => (0, 1),
        DockEdge.Left => (1, 0),
        DockEdge.Right => (-1, 0),
        _ => (0, -1),
    };

    /// <summary>Kapalı (çalışmayan) uygulamaya tıklanınca bir kez zıplar; hareket azaltmada zıplamaz.</summary>
    public static bool ShouldBounce(bool isRunning, bool reduceMotion) => !isRunning && !reduceMotion;

    /// <summary>
    /// Zıplamanın <paramref name="elapsedSeconds"/> anındaki yüksekliği (DIP, 0..14). Tasarımdaki anahtar kareler: 0 → %42'de
    /// 14 (cubic-bezier(.2,.7,.3,1), hızlı çıkış) → %100'de 0 (cubic-bezier(.55,0,.4,1), yumuşak iniş). Süre dışında 0.
    /// </summary>
    public static double BounceHeight(double elapsedSeconds)
    {
        if (elapsedSeconds <= 0 || elapsedSeconds >= BounceSeconds)
            return 0;

        var p = elapsedSeconds / BounceSeconds;
        if (p < BouncePeakAt)
            return BouncePeakDip * CubicBezier.Ease(0.2, 0.7, 0.3, 1, p / BouncePeakAt);

        return BouncePeakDip * (1 - CubicBezier.Ease(0.55, 0, 0.4, 1, (p - BouncePeakAt) / (1 - BouncePeakAt)));
    }

    /// <summary>Göstergenin hedef genişliği: etkin 16 (çizgi), çalışan 5 (nokta), çalışmayan noktanın genişliği (görünmez).</summary>
    public static double IndicatorWidth(bool running, bool active) =>
        running && active ? IndicatorLineWidth : IndicatorDotWidth;

    /// <summary>Göstergenin saydamlığı: çalışan uygulamada görünür, çalışmayanda yok.</summary>
    public static double IndicatorOpacity(bool running) => running ? 1 : 0;

    /// <summary>
    /// Etiketin hover başladıktan <paramref name="hoverSeconds"/> sonraki hâli: saydamlık (60 ms gecikme + 120 ms doğrusal) ve
    /// aşağıdan kayma (220 ms, cubic-bezier(.22,1,.36,1)). Gecikme sırasında görünmez.
    /// </summary>
    public static (double Opacity, double Rise) Label(double hoverSeconds)
    {
        var t = hoverSeconds - LabelDelaySeconds;
        if (t <= 0)
            return (0, LabelRiseDip);

        var opacity = Math.Min(1, t / LabelFadeSeconds);
        var rise = LabelRiseDip * (1 - CubicBezier.Ease(0.22, 1, 0.36, 1, Math.Min(1, t / LabelRiseSeconds)));
        return (opacity, rise);
    }

    /// <summary>Etiket hareketi bitti mi (sonra kare çizmeye gerek yok).</summary>
    public static bool LabelSettled(double hoverSeconds) =>
        hoverSeconds >= LabelDelaySeconds + Math.Max(LabelFadeSeconds, LabelRiseSeconds);
}

/// <summary>CSS <c>cubic-bezier(x1, y1, x2, y2)</c> zamanlama eğrisi: ilerleme x'e karşılık gelen y.</summary>
public static class CubicBezier
{
    public static double Ease(double x1, double y1, double x2, double y2, double x)
    {
        if (x <= 0)
            return 0;
        if (x >= 1)
            return 1;

        // x(t) = x için t: önce Newton (hızlı), yakınsamazsa ikiye bölme.
        var t = x;
        for (var i = 0; i < 8; i++)
        {
            var dx = Sample(x1, x2, t) - x;
            if (Math.Abs(dx) < 1e-6)
                return Sample(y1, y2, t);
            var d = Slope(x1, x2, t);
            if (Math.Abs(d) < 1e-6)
                break;
            t -= dx / d;
        }

        double lo = 0, hi = 1;
        t = x;
        for (var i = 0; i < 40; i++)
        {
            var v = Sample(x1, x2, t);
            if (Math.Abs(v - x) < 1e-6)
                break;
            if (v < x) lo = t; else hi = t;
            t = (lo + hi) / 2;
        }

        return Sample(y1, y2, t);
    }

    // B(t) = 3(1−t)²t·p1 + 3(1−t)t²·p2 + t³ (p0 = 0, p3 = 1).
    private static double Sample(double p1, double p2, double t) =>
        ((1 - 3 * p2 + 3 * p1) * t + (3 * p2 - 6 * p1)) * t * t + 3 * p1 * t;

    private static double Slope(double p1, double p2, double t) =>
        3 * (1 - 3 * p2 + 3 * p1) * t * t + 2 * (3 * p2 - 6 * p1) * t + 3 * p1;
}
