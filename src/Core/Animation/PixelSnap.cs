namespace Koy.Core.Animation;

/// <summary>
/// Kayma değerini ekranın tam pikseline oturtur. Yazılımla çizimde yarım piksellik kayma simgeyi, metni ve şeridi her
/// karede yeniden örnekletir (pahalı ve bulanık); tam pikselde yalnız kopyalanır.
/// </summary>
public static class PixelSnap
{
    /// <param name="dip">Kayma (DIP).</param>
    /// <param name="scale">Ekran ölçeği (1,25 = %125). Geçersizse değer olduğu gibi döner.</param>
    public static double Round(double dip, double scale) =>
        scale > 0 && double.IsFinite(dip) ? Math.Round(dip * scale, MidpointRounding.AwayFromZero) / scale : dip;
}
