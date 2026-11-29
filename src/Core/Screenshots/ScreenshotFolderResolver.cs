namespace Koy.Core.Screenshots;

/// <summary>
/// İzlenecek ekran görüntüsü klasörü: önce Windows'un bilinen "Screenshots" klasörü, yoksa Resimler\Screenshots.
/// Windows'a sorma Platform'da; burada yalnız seçim kararı vardır.
/// </summary>
public static class ScreenshotFolderResolver
{
    /// <param name="knownFolder">SHGetKnownFolderPath sonucu; çözülemediyse null.</param>
    /// <param name="picturesFolder">Resimler klasörü; çözülemediyse null.</param>
    /// <param name="exists">Klasör var mı (Platform'da Directory.Exists).</param>
    public static string? Resolve(string? knownFolder, string? picturesFolder, Func<string, bool> exists)
    {
        var fallback = string.IsNullOrWhiteSpace(picturesFolder)
            ? null
            : picturesFolder.TrimEnd('\\', '/') + "\\Screenshots";

        if (!string.IsNullOrWhiteSpace(knownFolder) && exists(knownFolder))
            return knownFolder;

        if (fallback is not null && exists(fallback))
            return fallback;

        // İkisi de yok (ilk ekran görüntüsünde Windows oluşturur): bilinen yol yine izlenmeye değer, Platform klasörü oluşturur.
        return !string.IsNullOrWhiteSpace(knownFolder) ? knownFolder : fallback;
    }
}
