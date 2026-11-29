using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Koy.Core.ColorPicker;
using Koy.Core.Diagnostics;
using Koy.Core.Display;
using Koy.Platform.Display;
using Koy.Platform.Shell;

namespace Koy.App.Features.ColorPicker;

/// <summary>
/// Ekrandan renk seçici. Kısayolla başlar; seçici açıkken ne kanca, ne zamanlayıcı, ne pencere vardır, hepsi
/// <see cref="Start"/> ile kurulur ve bitişte (tıklama, Esc, sağ tık, hata) <see cref="Teardown"/> ile sökülür.
/// Fare hareketi kancadan gelir; yoklama zamanlayıcısı yoktur (AGENTS.md #5). Tek örnek: açıkken yeniden basış iptal eder.
/// </summary>
public static class ColorPickerController
{
    private static readonly TimeSpan CopiedLifetime = TimeSpan.FromMilliseconds(700);

    private static ColorPickerHook? s_hook;
    private static ScreenPixelReader? s_reader;
    private static ColorPickerOverlayWindow? s_window;
    private static IReadOnlyList<DisplayMonitor> s_monitors = [];
    private static uint[] s_pixels = [];
    private static DispatcherTimer? s_closeTimer;

    private static bool IsPicking => s_hook is not null;

    /// <summary>Kısayol: kapalıysa başlatır, açıksa iptal eder.</summary>
    public static void Toggle()
    {
        if (IsPicking)
            Teardown();
        else if (s_window is null)
            Start();
    }

    private static void Start()
    {
        try
        {
            using (var monitors = new MonitorService())
                s_monitors = monitors.GetMonitors();

            s_pixels = new uint[ColorPickerMath.GridSize * ColorPickerMath.GridSize];
            s_reader = new ScreenPixelReader(ColorPickerMath.GridSize);
            s_window = new ColorPickerOverlayWindow();
            s_window.Show();

            var dispatcher = s_window.Dispatcher;
            s_hook = new ColorPickerHook(
                action => dispatcher.BeginInvoke(action),
                OnMove,
                OnAccept,
                Teardown);
            s_hook.Start();

            if (CursorHelper.GetPosition(out var x, out var y))
                OnMove(x, y);
        }
        catch (Exception ex)
        {
            CrashLog.Write("ColorPicker.Start", ex);
            Teardown();
        }
    }

    private static void OnMove(int x, int y)
    {
        if (s_hook is null || s_reader is null || s_window is null)
            return;

        try
        {
            var (left, top) = ColorPickerMath.GridOrigin(x, y);
            if (s_reader.Read(left, top, s_pixels))
                s_window.Update(x, y, ColorPickerMath.MonitorAt(s_monitors, x, y), s_pixels);
        }
        catch (Exception ex)
        {
            CrashLog.Write("ColorPicker.Move", ex);
            Teardown();
        }
    }

    // Kanca tıklamaları yutar: işleyicide hata olursa seçici sökülmeli, yoksa fare tıklamaları kalıcı olarak kaybolur.
    private static void OnAccept(int x, int y)
    {
        try
        {
            Accept(x, y);
        }
        catch (Exception ex)
        {
            CrashLog.Write("ColorPicker.Accept", ex);
            Teardown();
        }
    }

    private static void Accept(int x, int y)
    {
        if (s_hook is null || s_reader is null || s_window is null)
            return;

        var (left, top) = ColorPickerMath.GridOrigin(x, y);
        if (!s_reader.Read(left, top, s_pixels))
        {
            Teardown();
            return;
        }

        var hex = ColorPickerMath.ToHex(s_pixels[ColorPickerMath.CenterIndex()]);
        Copy(hex);

        // Kanca, okuyucu ve izleme biter; yalnız pencere onay için kısa süre kalır, tek atımlık zamanlayıcıyla kapanır.
        var window = s_window;
        window.ShowCopied();
        ReleaseInput();
        s_closeTimer = new DispatcherTimer(CopiedLifetime, DispatcherPriority.Normal, (_, _) => Teardown(), window.Dispatcher);
    }

    private static void ReleaseInput()
    {
        s_hook?.Dispose();
        s_hook = null;
        s_reader?.Dispose();
        s_reader = null;
    }

    private static void Teardown()
    {
        s_closeTimer?.Stop();
        s_closeTimer = null;
        ReleaseInput();
        s_window?.Close();
        s_window = null;
        s_monitors = [];
        s_pixels = [];
    }

    private static void Copy(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (ExternalException)
        {
            // Pano o anda başka bir uygulamada kilitli.
        }
    }
}
