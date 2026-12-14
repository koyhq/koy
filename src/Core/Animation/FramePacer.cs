namespace Koy.Core.Animation;

/// <summary>
/// Yay animasyonunun kare temposu: <c>CompositionTarget.Rendering</c> zamanlarından hangi karede adım atılacağına ve
/// adımın süresine karar verir. Yazılımla çizimde maliyet kare sayısıyla orantılı olduğundan yüksek yenilemeli ekranda
/// her kare çizilmez; ama adım hep ekran yenilemesinin tam katında atılır (144 Hz'de 2 karede bir = 72 kare/sn, düzenli).
/// Eski süre eşiği 144 Hz'de 3 karede bir (48 kare/sn), 90 Hz'de 2 karede bir (45 kare/sn) çiziyordu.
/// WPF aynı kare için olayı birden çok kez verebilir (aynı <c>RenderingTime</c>): o tekrarlar sayılmaz.
/// </summary>
public sealed class FramePacer
{
    private const double StallSeconds = 0.1;
    private const double StallStep = 1.0 / 60;

    private readonly int _minFramesPerSecond;
    private TimeSpan _last;
    private bool _hasLast;
    private double _interval;
    private double _pending;
    private int _frames;

    /// <param name="minFramesPerSecond">Adım hızı bunun altına inmez (ekran destekliyorsa).</param>
    public FramePacer(int minFramesPerSecond = 60)
    {
        _minFramesPerSecond = Math.Max(1, minFramesPerSecond);
    }

    /// <summary>Ölçülen ekran yenileme aralığı (sn); henüz yoksa 0.</summary>
    public double RefreshInterval => _interval;

    /// <summary>Kare döngüsü yeniden bağlanınca: önceki zaman ve biriken süre unutulur (aralık tahmini kalır).</summary>
    public void Reset()
    {
        _hasLast = false;
        _pending = 0;
        _frames = 0;
    }

    /// <summary>
    /// Kaç yenilemede bir adım atılır: en az <paramref name="minFramesPerSecond"/> kare/sn kalacak en büyük tam kat.
    /// 60 Hz → 1, 90 Hz → 1, 120 Hz → 2, 144 Hz → 2, 165 Hz → 2, 240 Hz → 4.
    /// </summary>
    public static int Stride(double refreshSeconds, int minFramesPerSecond = 60)
    {
        if (!(refreshSeconds > 0) || minFramesPerSecond <= 0)
            return 1;

        // Küçük pay: 120 Hz'in 8,4 ms'lik titreyen aralığı da 2 sayılsın (1,98 → 2).
        return Math.Max(1, (int)Math.Floor(1.0 / minFramesPerSecond / refreshSeconds + 0.05));
    }

    /// <summary>
    /// Yeni kare zamanı. Adım atılacaksa geçen süreyi (sn) döner, bu karede atlanacaksa null. İlk kare yalnız zamanı
    /// kaydeder; 100 ms'den uzun boşluktan (takılma, uyku) sonra tek bir 1/60 sn adım atılır, hareket sıçramaz.
    /// </summary>
    public double? Tick(TimeSpan renderingTime)
    {
        if (!_hasLast)
        {
            _hasLast = true;
            _last = renderingTime;
            return null;
        }

        var raw = (renderingTime - _last).TotalSeconds;
        if (raw <= 0)
            return null;

        _last = renderingTime;
        if (raw > StallSeconds)
        {
            _pending = 0;
            _frames = 0;
            return StallStep;
        }

        // Yenileme aralığı en kısa aralıktır: yazılımla çizimde kare sık kaçar (144 Hz'de 14, 21 ms), ortalama onu şişirip
        // adımı her olaya indirirdi. Daha kısa aralık gelince hemen iner, uzunlar yavaşça yükseltir (ekran değişirse).
        if (raw is >= 0.002 and <= 0.05)
            _interval = _interval <= 0 || raw < _interval ? raw : _interval + (raw - _interval) * 0.02;

        // Kaçan kareler de sayılır: 14 ms'lik olay 144 Hz'de iki yenilemedir.
        _pending += raw;
        _frames += _interval > 0 ? Math.Max(1, (int)Math.Round(raw / _interval)) : 1;
        if (_frames < Stride(_interval, _minFramesPerSecond))
            return null;

        var dt = Math.Min(_pending, StallSeconds);
        _pending = 0;
        _frames = 0;
        return dt;
    }
}
