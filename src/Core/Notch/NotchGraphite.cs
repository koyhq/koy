namespace Koy.Core.Notch;

/// <summary>
/// 0.3 "Grafit Ada" çentik görünümü kararları (tek tasarım): tek şekil, geri sekmesiz yay, iki etkinlikte ayrık kabarcık.
/// İki biçimde de çalışır (<see cref="NotchStyleMode"/>): ekrana yapışık (varsayılan) kulaklı ve ekranın üst kenarına
/// bitişik, köşeleri <see cref="NotchSizePolicy"/> tablosundan; yüzen ada ekrandan 10 DIP ayrık, kapalıyken tam hap,
/// açıkken 40 DIP köşe.
/// </summary>
public static class NotchGraphite
{
    /// <summary>Adanın ekranın üst kenarından uzaklığı (DIP).</summary>
    public const double TopOffsetDip = 10;

    /// <summary>Açık çentiğin köşe yarıçapı (DIP). Kapalı, Peek, gösterge ve kart tam hap (yükseklik/2).</summary>
    public const double ExpandedRadius = 40;

    /// <summary>
    /// Yay sertliği. Sönüm kritik (2·√k): hedefi aşmaz, geri sekmez; 236→620 DIP açılış ~0,5 sn'de durur (≤600 ms).
    /// Genişlik, yükseklik ve köşe aynı ω ile sürer, şekil tek parça dönüşür. Yarıda yön değişince hız korunur.
    /// </summary>
    public const double SpringStiffness = 400;

    /// <summary>Konum eşiği (DIP): bunun altındaki fark gözle görünmez, kare çizmeye değmez.</summary>
    public const double RestThreshold = 0.25;

    /// <summary>Hız eşiği (DIP/sn): karede 0,1 DIP'ten az kayma.</summary>
    public const double VelocityThreshold = 5;

    /// <summary>
    /// Animasyonda en çok kare hızı. Yazılımla çizimde maliyet kare sayısıyla orantılı: 144 Hz ekranda sınırsız açılış
    /// tek çekirdeğin ~%47'si, 60 sınırıyla ~%20 (ölçüm 2026-11-28; bütçe %25).
    /// </summary>
    public const int MaxFramesPerSecond = 60;

    /// <summary>Kare sınırının alt eşiği (sn): yenileme zamanlaması titrese de 60 Hz ekranda kare atlanmasın.</summary>
    public static double MinFrameInterval => 1.0 / MaxFramesPerSecond - 0.002;

    /// <summary>Kabarcığın çapı: kapalı çentiğin yüksekliği (DIP).</summary>
    public const double BubbleSize = NotchSizePolicy.CollapsedHeight;

    /// <summary>Kabarcıkla ada arasındaki boşluk (DIP).</summary>
    public const double BubbleGap = 8;

    /// <summary>Kabarcık gizliyken (adanın içinde) ölçeği; ayrılırken 1'e büyür.</summary>
    public const double BubbleHiddenScale = 0.6;

    /// <summary>
    /// Derinlik (1 px ışık, 2 px gölge çizgisi, kapak sızıntısı) yalnız Windows 11'de (22000+); Windows 10'da düz renk.
    /// </summary>
    public static bool UsesDepth(int osBuild) => osBuild >= 22000;

    /// <summary>Pencerenin ekranın üstünden uzaklığı (DIP): yapışıkta 0, yüzen adada 10.</summary>
    public static double TopOffset(NotchStyleMode style) =>
        NotchStyle.IsFloating(style) ? TopOffsetDip : 0;

    /// <summary>Fare kenar bölgesinin alt sınırı (piksel): ekranın üst kenarından çentiğin üstüne kadar.</summary>
    public static int EdgeTriggerBottomPixels(NotchStyleMode style, double dpiScaleY) =>
        NotchStyle.EdgeTriggerPixels + Koy.Core.Display.WindowPlacementMath.ToPixels(TopOffset(style), dpiScaleY);

    /// <summary>
    /// Köşe yarıçapı. Yüzen adada açık çentikte 40, öbür bütün hâllerde tam hap; yapışıkta kulaklı şeklin alt köşeleri
    /// tablodaki değer (<see cref="NotchTargetSize.PinnedRadius"/>).
    /// </summary>
    public static double CornerRadius(NotchStyleMode style, NotchTargetSize size)
    {
        if (!NotchStyle.IsFloating(style))
            return size.PinnedRadius;

        return size.Surface == NotchSurface.Expanded ? ExpandedRadius : size.Height / 2;
    }

    /// <summary>
    /// İkinci etkinlik kabarcığı görünsün mü: kapalı çentik müziği gösterirken (birincil etkinlik) bir zamanlayıcı da
    /// çalışıyorsa zamanlayıcı ayrı kabarcığa çıkar. Gösterge, kart, Peek ve açık çentikte kabarcık yoktur.
    /// </summary>
    public static bool ShowSecondActivity(NotchState state, bool osdActive, bool musicPlaying, bool timerRunning) =>
        state == NotchState.Collapsed && !osdActive && musicPlaying && timerRunning;

    /// <summary>Kabarcığın merkezinin tuval ortasına göre yatay konumu (DIP): adanın sağ kenarı + boşluk + yarıçap.</summary>
    public static double BubbleCenterX(double notchWidth) => notchWidth / 2 + BubbleGap + BubbleSize / 2;

    /// <summary>Kabarcık gizliyken merkezi: adanın içinde, sağ kenarın biraz solu (yapışkan ayrılmanın başlangıcı).</summary>
    public static double BubbleHiddenCenterX(double notchWidth) => notchWidth / 2 - BubbleSize;

    /// <summary>Açılışta içeriğin ilk parçası şekil büyürken bu kadar sonra başlar (sn); şekil o anda yolun ~%77'sinde.</summary>
    public const double EntranceDelay = 0.14;

    /// <summary>Ardışık parçalar arası (sn); karar 30–40 ms.</summary>
    public const double EntranceStep = 0.035;

    /// <summary>Bir parçanın solup yerine oturması (sn).</summary>
    public const double EntranceDuration = 0.22;

    /// <summary>Parçanın aşağıdan kayma mesafesi (DIP).</summary>
    public const double EntranceRise = 8;

    /// <summary>
    /// Açılışta <paramref name="index"/>. içerik parçasının ilerlemesi (0..1): kübik yavaşlayan, hedefi aşmaz.
    /// Saydamlık bu değer, kayma <see cref="EntranceRise"/>·(1 − değer).
    /// </summary>
    public static double EntranceProgress(int index, double elapsedSeconds)
    {
        var t = (elapsedSeconds - EntranceDelay - index * EntranceStep) / EntranceDuration;
        if (t <= 0)
            return 0;
        if (t >= 1)
            return 1;
        var inv = 1 - t;
        return 1 - inv * inv * inv;
    }

    /// <summary>Son parçanın da bittiği an (sn).</summary>
    public static double EntranceTotalSeconds(int count) =>
        count <= 0 ? 0 : EntranceDelay + (count - 1) * EntranceStep + EntranceDuration;
}
