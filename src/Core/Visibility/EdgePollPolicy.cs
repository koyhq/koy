using Koy.Core.Dock;
using Koy.Core.Shell;

namespace Koy.Core.Visibility;

/// <summary>
/// Gizli çentik ya da dock için kenar yoklamasının aralığı. İmleç tetik kenarına yakınken sık (tepki gecikmesi
/// fark edilmez), uzaktayken seyrek yoklanır: boşta saniyede 10 yerine ~3 uyanma (AGENTS #5, "boşta işlemci sıfır").
/// Uzaktan kenara tek hamlede gelen imleç en geç bir <see cref="Far"/> aralığında yakalanır.
/// </summary>
public static class EdgePollPolicy
{
    public static readonly TimeSpan Near = TimeSpan.FromMilliseconds(100);
    public static readonly TimeSpan Far = TimeSpan.FromMilliseconds(250);

    /// <summary>Yakın bandın genişliği (DIP): bu kadar içerideki imleç kenara her an varabilir sayılır.</summary>
    public const double NearBandDip = 160;

    /// <summary>İmlecin monitörün verilen kenarına uzaklığı (piksel); imleç bu monitörde değilse <see cref="int.MaxValue"/>.</summary>
    public static int DistanceToEdge(DockEdge edge, int x, int y, WindowRect bounds)
    {
        if (x < bounds.Left || x >= bounds.Right || y < bounds.Top || y >= bounds.Bottom)
            return int.MaxValue;

        return edge switch
        {
            DockEdge.Top => y - bounds.Top,
            DockEdge.Left => x - bounds.Left,
            DockEdge.Right => bounds.Right - 1 - x,
            _ => bounds.Bottom - 1 - y,
        };
    }

    /// <summary>Kenara en yakın uzaklık (piksel) ve monitör ölçeğiyle yoklama aralığı.</summary>
    public static TimeSpan IntervalFor(int distancePx, double dpiScale) =>
        distancePx <= NearBandDip * Math.Max(dpiScale, 1.0) ? Near : Far;
}
