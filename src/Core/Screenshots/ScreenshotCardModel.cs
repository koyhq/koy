using Koy.Core.Notch;

namespace Koy.Core.Screenshots;

/// <summary>Kartın üç eyleminin çevrilmiş yazıları (Core resx'e erişemez).</summary>
public sealed record ScreenshotCardLabels(string AddToShelf, string Open, string ShowInFolder);

/// <summary>
/// Ekran görüntüsü kartı: küçük resim, dosya adı ve üç eylem. Kart yüzeyi ortaktır (<see cref="NotchCard"/>); bu sınıf yalnız
/// modeli kurar ve eski kartın geç gösterilmesini önler.
/// </summary>
public static class ScreenshotCardModel
{
    public const int MaxTitleLength = 40;

    /// <summary>Kaydedilmesinden bu kadar sonra kart artık gösterilmez (çentik açıkken bekleyen kart bayatlar).</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(30);

    /// <summary>Kartın ekranda kalma süresi.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(6);

    public static NotchCard Build(string path, ScreenshotCardLabels labels) =>
        new(
            NotchCardKind.Screenshot,
            Truncate(ScreenshotFilter.GetFileName(path)),
            "",
            PrimaryActionLabel: labels.AddToShelf,
            SecondaryActionLabel: labels.Open,
            TertiaryActionLabel: labels.ShowInFolder,
            ThumbnailPath: path);

    public static bool IsFresh(DateTimeOffset savedAt, DateTimeOffset now) => now - savedAt <= MaxAge;

    /// <summary>Uzun adın başı korunur, uzantı sonda kalır.</summary>
    public static string Truncate(string name)
    {
        if (name.Length <= MaxTitleLength)
            return name;

        var dot = name.LastIndexOf('.');
        var ext = dot > 0 && name.Length - dot <= 5 ? name[dot..] : "";
        return name[..(MaxTitleLength - ext.Length - 1)] + "…" + ext;
    }
}

/// <summary>Ekran görüntüsü izleyicisinin sözleşmesi; uygulaması Platform'da. Olay arka plan iş parçacığından gelir.</summary>
public interface IScreenshotWatcher : IDisposable
{
    /// <summary>Tamamen yazılmış yeni bir ekran görüntüsünün tam yolu.</summary>
    event Action<string>? ScreenshotSaved;
}
