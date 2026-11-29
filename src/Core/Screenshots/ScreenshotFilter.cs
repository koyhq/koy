namespace Koy.Core.Screenshots;

/// <summary>
/// Ekran görüntüsü klasöründe hangi dosyaların karta konu olacağı. Saf karar: klasörde başka şeyler de oluşabilir
/// (geçici yazım dosyaları, gizli dosyalar, resim olmayanlar); yalnız tamamlanmış resim dosyaları geçer.
/// </summary>
public static class ScreenshotFilter
{
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp"];

    // Yazan uygulamanın bitene kadar kullandığı geçici adlar (ör. "shot.png.tmp" ya da "~shot.png").
    private static readonly string[] TempMarkers = [".tmp", ".temp", ".part", ".partial", ".crdownload", ".download"];

    public static bool IsCandidate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var name = GetFileName(path);
        if (name.Length == 0 || name[0] is '~' or '.')
            return false;

        var lower = name.ToLowerInvariant();
        foreach (var marker in TempMarkers)
        {
            if (lower.Contains(marker, StringComparison.Ordinal))
                return false;
        }

        foreach (var ext in ImageExtensions)
        {
            if (lower.EndsWith(ext, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    // Saf ve platformdan bağımsız kalsın diye Path yerine elle ayrılır.
    internal static string GetFileName(string path)
    {
        var index = path.LastIndexOfAny(['\\', '/']);
        return index < 0 ? path : path[(index + 1)..];
    }
}
