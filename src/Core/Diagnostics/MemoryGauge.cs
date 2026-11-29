using System.Globalization;

namespace Koy.Core.Diagnostics;

/// <summary>Koy penceresindeki bellek göstergesinin değerleri: MB, metin, doluluk yüzdesi ve seviye.</summary>
/// <param name="Level">0: hedef içinde, 1: hedef aşıldı ama kabul sınırı içinde, 2: kabul sınırı aşıldı.</param>
public readonly record struct MemoryGaugeValue(double Mb, string Text, double Percent, int Level);

/// <summary>
/// Bellek göstergesinin kararı (Genel › Performans): AGENTS #1 bütçesine (boşta 150 MB hedef, 200 MB kabul) göre
/// yüzde ve seviye. Ölçülemezse uydurma değer gösterilmez ("–").
/// </summary>
public static class MemoryGauge
{
    /// <summary>Boşta private bellek hedefi (MB). Çok ekran / açık panellerle <see cref="LimitMb"/>'a kadar kabul.</summary>
    public const double TargetMb = 150.0;

    public const double LimitMb = 200.0;

    /// <param name="bytes">Özel çalışma kümesi; null ya da 0 altı ölçülemedi demek.</param>
    public static MemoryGaugeValue For(long? bytes, CultureInfo? culture = null)
    {
        if (bytes is not > 0)
            return new MemoryGaugeValue(0, "–", 0, 0);

        var mb = Math.Round(bytes.Value / (1024.0 * 1024.0), 1);
        var c = culture ?? CultureInfo.CurrentCulture;
        return new MemoryGaugeValue(
            mb,
            string.Create(c, $"{mb:N1} MB / {TargetMb:N0} MB"),
            Math.Clamp(mb / TargetMb * 100.0, 0, 100),
            mb > LimitMb ? 2 : mb > TargetMb ? 1 : 0);
    }
}
