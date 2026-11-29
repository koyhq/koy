namespace Koy.Core.Power;

/// <summary>Uykuyu ve ekran kapanmasını neden engellediğimiz.</summary>
public enum KeepAwakeReason
{
    /// <summary>Engel yok.</summary>
    None,

    /// <summary>Kullanıcı Kontrol'deki "Uyanık tut" döşemesini açtı.</summary>
    Manual,

    /// <summary>Bir Odak (Pomodoro çalışma) oturumu sürüyor ve "Odak sırasında uyanık tut" ayarı açık.</summary>
    Focus
}

/// <summary>Elle açma, Odak oturumu ve ayarın birleşik kararı (saf, testli).</summary>
public static class KeepAwakePolicy
{
    /// <summary>Elle açık her zaman kazanır (Odak bitince de sürer); yoksa ayar açık ve Odak çalışıyorsa Odak.</summary>
    public static KeepAwakeReason Decide(bool manualOn, bool autoDuringFocus, bool focusRunning)
    {
        if (manualOn)
            return KeepAwakeReason.Manual;

        return autoDuringFocus && focusRunning ? KeepAwakeReason.Focus : KeepAwakeReason.None;
    }
}
