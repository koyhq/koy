using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Koy.App.Features.Home;
using Koy.App.Features.Music;
using Koy.Core.Media;
using Koy.Core.Notch;

namespace Koy.UiSnapshots;

public static partial class Program
{
    // Tek pencere ve oynatıcı kullanılır. Böylece bir önceki parçadan kalan fırçalar da yakalanır.
    private static void RenderMusicColors(Func<string, string> name)
    {
        var track = new MediaInfo("Altın Saat", "Ufuk", "Spotify.exe", true, MusicCover(warm: true));
        using var media = new FakeMedia(track);
        var set = MakeNotch(music: true, media: media);
        using var vm = set.Vm;
        vm.Controller.Expand(NotchPanel.Home);
        vm.ShowHomePageCommand.Execute(NotchHomePage.Music);
        vm.Music.SetCardStyle(MusicCardStyle.Tinted);

        (Brush Surface, Color Accent) Capture(string id, bool tinted)
        {
            Flush();
            ShotNotch(set, name(id), expanded: true);
            var home = FindDescendant<HomePanel>((DependencyObject)set.Window.Content);
            if (home is null || home.FindName("MusicFace") is not Border { Background: { } surface } ||
                home.FindName("MusicWave") is not AkintiWave { ActualWidth: > 0, Fill: SolidColorBrush accent })
                throw new InvalidOperationException($"Müzik kartı veya dalga görünmüyor ({id}).");

            if (vm.Music.HasTint != tinted || (tinted && surface != vm.Music.CardBrush))
                throw new InvalidOperationException($"Beklenen kapak rengi karta uygulanmadı ({id}).");

            var expected = vm.Music.TrackAccent ?? home.FindResource("KoyNotchText") as SolidColorBrush;
            if (accent != expected || home.FindName("PlayPauseButton") is not Button button || button.Background != accent ||
                home.FindName("PositionLabel") is not TextBlock position || position.Foreground != accent ||
                home.FindName("DurationLabel") is not TextBlock duration || duration.Foreground != accent)
                throw new InvalidOperationException($"Dalga, süreler ve oynat düğmesi aynı vurgu rengini kullanmalı ({id}).");

            Console.WriteLine($"Müzik {id} zemin {surface}, dalga {accent.Color}");
            return (surface, accent.Color);
        }

        var gold = Capture("01-altin", true);
        media.Set(track with { Title = "Kutup Işıkları", Thumbnail = MusicCover(warm: false) });
        var violet = Capture("02-mor", true);
        if (gold.Accent == violet.Accent || gold.Surface.ToString(CultureInfo.InvariantCulture) == violet.Surface.ToString(CultureInfo.InvariantCulture))
            throw new InvalidOperationException("Parça değiştiğinde zemin ve dalga kapakla birlikte değişmeli.");

        vm.Music.SetCardStyle(MusicCardStyle.Neutral);
        var flat = Capture("03-duz", false);
        if (flat.Accent != violet.Accent || flat.Surface == violet.Surface)
            throw new InvalidOperationException("Düz stilde zemin nötrleşirken dalga kapak rengini korumalı.");

        vm.Music.SetCardStyle(MusicCardStyle.Tinted);
        media.Set(track with { Title = "Sessiz Sokak", Thumbnail = null });
        var empty = Capture("04-kapaksiz", false);
        if (vm.Music.TrackAccent is not null || empty.Accent == violet.Accent || empty.Surface.ToString(CultureInfo.InvariantCulture) != flat.Surface.ToString(CultureInfo.InvariantCulture) || vm.Music.CardBrush is not null)
            throw new InvalidOperationException("Kapaksız parçaya geçildiğinde önceki kapak rengi temizlenmedi.");
    }

    private static byte[] MusicCover(bool warm)
    {
        const int size = 256;
        var cover = new DrawingVisual();
        using (var dc = cover.RenderOpen())
        {
            var sky = warm
                ? new LinearGradientBrush(Color.FromRgb(0x9C, 0x3E, 0x14), Color.FromRgb(0xFF, 0xBF, 0x42), 65)
                : new LinearGradientBrush(Color.FromRgb(0x31, 0x14, 0x80), Color.FromRgb(0xAF, 0x62, 0xE0), 65);
            dc.DrawRectangle(sky, null, new Rect(0, 0, size, size));
            dc.DrawEllipse(warm ? Brushes.LightYellow : Brushes.Turquoise, null, new Point(164, 96), 53, 53);
            dc.DrawEllipse(warm ? Brushes.Sienna : Brushes.DarkSlateBlue, null, new Point(42, 308), 260, 178);
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(cover);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
