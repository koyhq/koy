namespace Koy.Core.Shell;

/// <summary>
/// Oturum kapanırken veya uygulama çıkışında görev çubuğu geri getirildikten sonra dock'un pencere olaylarıyla
/// yeniden gizlemesini bastırır. Oturum kapanışı başka uygulamaca iptal edilirse süre dolunca bastırma biter;
/// uygulama çıkışı (<see cref="BeginAppExit"/>) ise kalıcıdır ama oturum kapanışının <c>keepPending</c> kipini açmaz.
/// </summary>
public sealed class TaskbarShutdownGuard(long suppressMs = TaskbarShutdownGuard.DefaultSuppressMs)
{
    public const long DefaultSuppressMs = 20_000;

    private long _until = long.MinValue;
    private bool _exiting;

    /// <summary>Oturum kapanışı başladı: şu andan <c>suppressMs</c> sonrasına kadar gizleme bastırılır ve dosya korunur.</summary>
    public void Begin(long nowMs) => _until = nowMs + suppressMs;

    /// <summary>Koy'un kendi çıkışı başladı: yeni gizleme çağrıları kalıcı olarak bastırılır, durum dosyası temizlenir.</summary>
    public void BeginAppExit() => _exiting = true;

    /// <summary>Oturum kapanışı sürüyor mu (durum dosyasını korumak için).</summary>
    public bool IsSuppressed(long nowMs) => nowMs < _until;

    /// <summary>Görev çubuğunu yeniden gizlemek bastırılmalı mı (oturum kapanışı ya da uygulama çıkışı).</summary>
    public bool IsHideSuppressed(long nowMs) => _exiting || IsSuppressed(nowMs);
}
