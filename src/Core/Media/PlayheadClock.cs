namespace Koy.Core.Media;

/// <summary>Açık kart imlecinin konumu. Çizim sıklığına bağlı değildir, bildirimler arasında tekdüze saatle ilerler.</summary>
public sealed class PlayheadClock
{
    private TimeSpan _anchor;
    private TimeSpan _duration;
    private double _seconds;
    private double _correction;
    private bool _playing;

    private double? _heldFraction;
    public bool IsHeld => _heldFraction.HasValue;

    public double FractionAt(TimeSpan now) =>
        _heldFraction ?? (_duration > TimeSpan.Zero ? SecondsAt(now) / _duration.TotalSeconds : 0);

    // Oynatıcı onay verene kadar yalnız çizimi dondur. Alttaki saat başarısız komutta kaldığı yerden okunur.
    public void Hold(TimeSpan now) => _heldFraction = FractionAt(now);

    public void Release() => _heldFraction = null;

    private double SecondsAt(TimeSpan now)
    {
        var elapsed = _playing ? Math.Max(0, (now - _anchor).TotalSeconds) : 0;
        // Küçük saat farklarını iki saniyede kapat. Bir saniye geriden gelen bildirimde bile imleç geri gitmez.
        var offset = _correction * Math.Min(1, elapsed / 2);
        return Math.Clamp(_seconds + elapsed + offset, 0, _duration.TotalSeconds);
    }

    public void SetPlaying(bool playing, TimeSpan now)
    {
        if (_playing == playing)
            return;

        if (playing)
            Release();
        _seconds = _heldFraction * _duration.TotalSeconds ?? SecondsAt(now);
        _anchor = now;
        _correction = 0;
        _playing = playing;
    }

    public void Synchronize(TimeSpan position, TimeSpan duration, bool playing, TimeSpan now, bool jump = false)
    {
        // Bekleyen duraklatma sırasında gelen zaman bildirimleri noktayı sürüklemez.
        if (jump || duration != _duration || (!playing && _heldFraction is { } held &&
            Math.Abs(position.TotalSeconds - held * duration.TotalSeconds) > 2))
            Release();
        var current = SecondsAt(now);
        var delta = position.TotalSeconds - current;
        var smooth = !jump && playing && _playing && duration == _duration &&
            Math.Abs(delta) <= 1 && position > TimeSpan.Zero && position < duration;
        _duration = duration > TimeSpan.Zero ? duration : TimeSpan.Zero;
        _seconds = smooth ? current : Math.Clamp(position.TotalSeconds, 0, _duration.TotalSeconds);
        _correction = smooth ? delta : 0;
        _anchor = now;
        _playing = playing;
    }
}
