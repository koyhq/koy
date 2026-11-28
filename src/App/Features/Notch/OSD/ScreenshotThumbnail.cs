using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Koy.App.Features.Notch.OSD;

/// <summary>
/// Ekran görüntüsü kartının küçük resmi. Tam boy resim bellekte tutulmaz (AGENTS #9): gösterilecek boyutta çözülür,
/// akış hemen kapanır (OnLoad), sonuç dondurulur; bu yüzden herhangi bir iş parçacığında çağrılabilir.
/// </summary>
public static class ScreenshotThumbnail
{
    public const int DecodeWidth = 160;

    /// <summary>Çözülemeyen ya da okunamayan dosya için null; kart simgesiyle yetinir.</summary>
    public static ImageSource? Load(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = DecodeWidth;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }
}
