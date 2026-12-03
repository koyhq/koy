using Koy.Core.Power;
using Koy.Core.Timers;

namespace Koy.App.Features.Notch;

/// <summary>
/// Çentik bir ayar yüzünden yeniden kurulurken (<see cref="App.ReloadNotch"/>) eski örnekten yenisine geçen durum. Görünüme
/// bağlı olmayan ve kullanıcının emeği olan şeyler kaybolmasın diye: Pomodoro, sayaç ve kronometre, elle açılmış "Uyanık
/// tut" ve sabitlenmemiş pano geçmişi (servis son kullanıcı bırakınca atılır). Yeni örnek <see cref="NotchFeature.Start"/>
/// içinde zamanlayıcıları ve uyanık tutmayı sahiplenir; pano geçmişini kendisi alır, eskisinin tuttuğu pay sonra bırakılır.
/// Sahiplenilmeyen her şey <see cref="ReleaseUnclaimed"/> ile atılır (ör. çentik kapatıldı).
/// </summary>
public sealed class NotchCarryOver
{
    internal FocusTimers? Timers { get; set; }
    internal KeepAwakeController? KeepAwake { get; set; }
    internal bool HoldsClipboardHistory { get; set; }

    internal FocusTimers? TakeTimers()
    {
        var timers = Timers;
        Timers = null;
        return timers;
    }

    internal KeepAwakeController? TakeKeepAwake()
    {
        var keepAwake = KeepAwake;
        KeepAwake = null;
        return keepAwake;
    }

    /// <summary>Yeni örneğin almadığı durumu atar; pano geçmişinde eski örneğin payını bırakır (yeni örnek aldıysa servis yaşar).</summary>
    public void ReleaseUnclaimed(SharedServices services)
    {
        TakeTimers()?.Dispose();
        TakeKeepAwake()?.Dispose();
        if (HoldsClipboardHistory)
        {
            HoldsClipboardHistory = false;
            services.ReleaseClipboardHistory();
        }
    }
}
