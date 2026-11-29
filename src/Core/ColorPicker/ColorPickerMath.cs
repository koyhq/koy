using Koy.Core.Display;
using Koy.Core.Shell;

namespace Koy.Core.ColorPicker;

/// <summary>
/// Renk seçicinin saf hesapları: hex biçimi, büyüteç ızgarasının ekran bölgesi, imleç konumundan
/// yer paylaşım penceresinin fiziksel piksel konumu. Win32 ve WPF yok; ekran okuma Platform'dadır.
/// </summary>
public static class ColorPickerMath
{
    /// <summary>Büyüteçteki piksel sayısı (kenar). Tek olmalı: ortadaki piksel imlecin altındadır.</summary>
    public const int GridSize = 11;

    /// <summary>Büyütecin her piksel için DIP karşılığı.</summary>
    public const int Zoom = 8;

    /// <summary>Yer paylaşımının imleçten uzaklığı (DIP): ızgaranın kendini yakalamaması için ızgaradan büyüktür.</summary>
    public const double CursorOffsetDip = 24;

    /// <summary>"#RRGGBB" (büyük harf). Alfa yok sayılır.</summary>
    public static string ToHex(byte r, byte g, byte b) => $"#{r:X2}{g:X2}{b:X2}";

    /// <summary>0xAARRGGBB değeri için hex; alt 24 bit RGB'dir, alfa yok sayılır.</summary>
    public static string ToHex(uint argb) => ToHex((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    /// <summary>
    /// İmlecin (fiziksel piksel) etrafındaki <paramref name="size"/> kenarlı karenin sol-üst köşesi.
    /// Tek boyutta imleç tam ortadaki pikseldir.
    /// </summary>
    public static (int Left, int Top) GridOrigin(int cursorX, int cursorY, int size = GridSize) =>
        (cursorX - size / 2, cursorY - size / 2);

    /// <summary>Izgaradaki ortadaki pikselin dizini (satır * size + sütun).</summary>
    public static int CenterIndex(int size = GridSize) => (size / 2) * size + size / 2;

    /// <summary>
    /// Fiziksel pikseldeki imleç noktasının bulunduğu monitör; hiçbirinde değilse (kenar yuvarlaması) en yakını.
    /// Boş listede null.
    /// </summary>
    public static DisplayMonitor? MonitorAt(IReadOnlyList<DisplayMonitor> monitors, int x, int y)
    {
        DisplayMonitor? best = null;
        long bestDistance = long.MaxValue;
        foreach (var monitor in monitors)
        {
            if (monitor.Bounds.Contains(x, y))
                return monitor;

            var dx = Math.Max(0, Math.Max(monitor.Bounds.Left - x, x - (monitor.Bounds.Right - 1)));
            var dy = Math.Max(0, Math.Max(monitor.Bounds.Top - y, y - (monitor.Bounds.Bottom - 1)));
            var distance = (long)dx * dx + (long)dy * dy;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = monitor;
            }
        }

        return best;
    }

    /// <summary>
    /// Yer paylaşım penceresinin fiziksel piksel dikdörtgeni. Boyut ve uzaklık imlecin bulunduğu monitörün ölçeğiyle
    /// pikselleşir (karışık DPI); sağ ya da alt kenara sığmazsa imlecin öbür yanına geçer, monitörden taşmaz.
    /// </summary>
    public static WindowRect OverlayRect(DisplayMonitor monitor, int cursorX, int cursorY, double widthDip, double heightDip)
    {
        var width = ToPixels(widthDip, monitor.DpiScaleX);
        var height = ToPixels(heightDip, monitor.DpiScaleY);
        var offsetX = ToPixels(CursorOffsetDip, monitor.DpiScaleX);
        var offsetY = ToPixels(CursorOffsetDip, monitor.DpiScaleY);
        var bounds = monitor.Bounds;

        var left = cursorX + offsetX;
        if (left + width > bounds.Right)
            left = cursorX - offsetX - width;

        var top = cursorY + offsetY;
        if (top + height > bounds.Bottom)
            top = cursorY - offsetY - height;

        left = Math.Clamp(left, bounds.Left, Math.Max(bounds.Left, bounds.Right - width));
        top = Math.Clamp(top, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - height));
        return new WindowRect(left, top, left + width, top + height);
    }

    private static int ToPixels(double dip, double scale) => (int)Math.Round(dip * (scale <= 0 ? 1 : scale));
}
