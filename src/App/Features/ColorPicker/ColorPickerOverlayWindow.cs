using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Koy.App.Resources;
using Koy.Core.ColorPicker;
using Koy.Core.Display;
using Koy.Platform.Shell;

namespace Koy.App.Features.ColorPicker;

/// <summary>
/// Renk seçicinin imleci izleyen küçük penceresi: büyütülmüş piksel ızgarası, ortadaki rengin kutusu ve hex değeri.
/// Tıklamayı ve odağı geçirir (girdiyi <see cref="ColorPickerHook"/> yutar); yalnız seçici açıkken yaşar.
/// </summary>
public sealed class ColorPickerOverlayWindow : Window
{
    private const double GridDip = ColorPickerMath.GridSize * ColorPickerMath.Zoom;
    private const double PaddingDip = 10;
    private const double WindowWidthDip = 160;
    private const double WindowHeightDip = PaddingDip * 2 + GridDip + 6 + 18 + 2 + 14;

    private readonly WriteableBitmap _bitmap = new(ColorPickerMath.GridSize, ColorPickerMath.GridSize, 96, 96, PixelFormats.Bgra32, null);
    private readonly uint[] _frame = new uint[ColorPickerMath.GridSize * ColorPickerMath.GridSize];
    private readonly SolidColorBrush _swatch = new(Colors.Black);
    private readonly TextBlock _hex;
    private readonly TextBlock _hint;

    private DisplayMonitor? _monitor;
    private int _cursorX;
    private int _cursorY;
    private nint _hwnd;

    public ColorPickerOverlayWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Width = WindowWidthDip;
        Height = WindowHeightDip;
        Left = -10000;
        Top = -10000;

        var image = new Image
        {
            Source = _bitmap,
            Width = GridDip,
            Height = GridDip,
            Stretch = Stretch.Fill,
            SnapsToDevicePixels = true,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);

        // Ortadaki (imlecin altındaki) pikseli işaretleyen çift çerçeve: açık ve koyu zeminde okunur.
        var cell = ColorPickerMath.Zoom;
        var center = (ColorPickerMath.GridSize / 2) * cell;
        var marker = new Canvas { Width = GridDip, Height = GridDip, IsHitTestVisible = false };
        marker.Children.Add(Outline(center - 1, cell + 2, Brushes.Black));
        marker.Children.Add(Outline(center, cell, Brushes.White));

        var picture = new Grid { Width = GridDip, Height = GridDip, HorizontalAlignment = HorizontalAlignment.Center };
        picture.Children.Add(image);
        picture.Children.Add(marker);
        var pictureFrame = new Border { BorderThickness = new Thickness(1), Child = picture, HorizontalAlignment = HorizontalAlignment.Center };
        pictureFrame.SetResourceReference(Border.BorderBrushProperty, "KoyBorderStrong");

        var swatch = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = _swatch, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 0) };
        swatch.SetResourceReference(Border.BorderBrushProperty, "KoyBorderStrong");
        _hex = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center };
        _hex.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextPrimary");
        var hexRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 2) };
        hexRow.Children.Add(swatch);
        hexRow.Children.Add(_hex);

        _hint = new TextBlock { FontSize = 10, Text = Strings.Get("ColorPickerHint"), HorizontalAlignment = HorizontalAlignment.Center };
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextSecondary");

        var stack = new StackPanel();
        stack.Children.Add(pictureFrame);
        stack.Children.Add(hexRow);
        stack.Children.Add(_hint);

        var frame = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(PaddingDip),
            Child = stack
        };
        frame.SetResourceReference(Border.BackgroundProperty, "KoyBgWindow");
        frame.SetResourceReference(Border.BorderBrushProperty, "KoyBorderStrong");
        Content = frame;

        DpiChanged += (_, _) => Place();
    }

    private static Rectangle Outline(double offset, double size, Brush stroke)
    {
        var rect = new Rectangle { Width = size, Height = size, Stroke = stroke, StrokeThickness = 1, SnapsToDevicePixels = true };
        Canvas.SetLeft(rect, offset);
        Canvas.SetTop(rect, offset);
        return rect;
    }

    /// <summary>Izgarayı ve konumu yeniler. <paramref name="argb"/> ızgara satırlarıdır (alt 24 bit RGB).</summary>
    public void Update(int cursorX, int cursorY, DisplayMonitor? monitor, ReadOnlySpan<uint> argb)
    {
        for (var i = 0; i < _frame.Length; i++)
            _frame[i] = argb[i] | 0xFF000000;

        _bitmap.WritePixels(new Int32Rect(0, 0, ColorPickerMath.GridSize, ColorPickerMath.GridSize), _frame, ColorPickerMath.GridSize * 4, 0);

        var centerValue = _frame[ColorPickerMath.CenterIndex()];
        _swatch.Color = Color.FromRgb((byte)(centerValue >> 16), (byte)(centerValue >> 8), (byte)centerValue);
        _hex.Text = ColorPickerMath.ToHex(centerValue);

        _cursorX = cursorX;
        _cursorY = cursorY;
        _monitor = monitor;
        Place();
    }

    /// <summary>Kopyalama sonrası kısa onay: ipucu satırı "Kopyalandı" olur.</summary>
    public void ShowCopied()
    {
        _hint.Text = Strings.Get("ColorPickerCopied");
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        WindowStyles.ApplyToolWindowAndNoActivate(_hwnd);
        WindowStyles.SetClickThrough(_hwnd, true);
        Place();
    }

    // Hedef ekranın kendi ölçeğiyle piksel konumu; başka DPI'daki ekrana geçiliyorsa önce yalnız taşınır, DpiChanged'de boyutlanır.
    private void Place()
    {
        if (_hwnd == 0 || _monitor is null)
            return;

        var rect = ColorPickerMath.OverlayRect(_monitor, _cursorX, _cursorY, WindowWidthDip, WindowHeightDip);
        var sameDpi = Math.Abs(VisualTreeHelper.GetDpi(this).DpiScaleX - _monitor.DpiScaleX) < 0.01;
        WindowStyles.SetBounds(_hwnd, rect, resize: sameDpi);
    }
}
