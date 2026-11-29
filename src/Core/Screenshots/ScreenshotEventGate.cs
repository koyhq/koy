namespace Koy.Core.Screenshots;

/// <summary>
/// Dosya izleyicisinin olay yağmurunu (aynı dosya için Created + Changed + Renamed) tek karta indirir.
/// Bir dosya işlenirken ya da yakın zamanda işlendiyse yeni olay yok sayılır. Saf ve testlidir; zamanı çağıran verir.
/// İş parçacığı güvenlidir (izleyici olayları thread pool'dan gelir).
/// </summary>
public sealed class ScreenshotEventGate(TimeSpan? cooldown = null)
{
    /// <summary>Bir dosya işlendikten sonra aynı yol için gelen olaylar bu süre yok sayılır.</summary>
    public static readonly TimeSpan DefaultCooldown = TimeSpan.FromSeconds(10);

    private const int MaxRemembered = 64;

    private readonly TimeSpan _cooldown = cooldown ?? DefaultCooldown;
    private readonly Dictionary<string, DateTimeOffset> _handled = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    /// <summary>True: bu dosya için yeni bir işlem başlatılmalı (süzgeçten geçti, işlenmiyor, yakın zamanda işlenmedi).</summary>
    public bool TryBegin(string path, DateTimeOffset now)
    {
        if (!ScreenshotFilter.IsCandidate(path))
            return false;

        lock (_gate)
        {
            if (_pending.Contains(path))
                return false;

            if (_handled.TryGetValue(path, out var at) && now - at < _cooldown)
                return false;

            _pending.Add(path);
            return true;
        }
    }

    /// <summary>İşlem bitti (başarıyla ya da vazgeçilerek); aynı yol bekleme süresi boyunca yeniden başlamaz.</summary>
    public void Complete(string path, DateTimeOffset now)
    {
        lock (_gate)
        {
            _pending.Remove(path);
            _handled[path] = now;

            if (_handled.Count <= MaxRemembered)
                return;

            // Bellek sınırlı kalsın: süresi dolanlar atılır.
            foreach (var key in _handled.Where(p => now - p.Value >= _cooldown).Select(p => p.Key).ToList())
                _handled.Remove(key);
        }
    }
}
