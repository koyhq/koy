namespace Koy.Core.Screenshots;

/// <summary>
/// Dosya "yazıldı" olayı geldiğinde yazan uygulama dosyayı hâlâ tutuyor olabilir. Açılabilene kadar kısa, giderek
/// uzayan aralıklarla yeniden denenir; toplam bekleme sınırlıdır ve sınırı aşan dosyadan vazgeçilir.
/// </summary>
public static class ScreenshotReadyPolicy
{
    /// <summary>İlk denemeden önceki bekleme: olay yağmuru dinsin, yazım başlasın.</summary>
    public static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(350);

    public const int MaxAttempts = 8;

    /// <summary>Başarısız <paramref name="attempt"/>. denemeden (1'den başlar) sonraki bekleme; 100 ms'den başlar, katlanır, 1,6 sn'de sınırlanır.</summary>
    public static TimeSpan BackoffAfter(int attempt)
    {
        var step = Math.Clamp(attempt, 1, 5);
        return TimeSpan.FromMilliseconds(100 * (1 << (step - 1)));
    }

    public static bool ShouldRetry(int attemptsMade) => attemptsMade < MaxAttempts;
}
