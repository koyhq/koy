using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Koy.App.Features.Dock;
using Koy.Core.Dock;
using Koy.Core.Settings;

namespace Koy.UiSnapshots;

/// <summary>
/// Çalışan dock'ta kip değişimi (<c>--scene dock-kip-degisimi</c>): gerçek DockWindow ekranda kapsül olarak açılır, ayar
/// yolundaki gibi (<see cref="DockWindow.SetViewModel"/>, DockFeature.RebuildViewModel) tam genişliğe ve yeniden kapsüle
/// geçirilir; sonunda pencereye sahte WM_DPICHANGED (144, sonra 96) gönderilir. Her adımda Win32 penceresi (GetWindowRect)
/// ile WPF düzeni (ActualWidth, kök içerik) karşılaştırılır. Hedef monitörlü (piksel yolu) ve monitörsüz (DIP yolu), üç
/// yakınlık kipiyle (Yer ayır, Kaç, Aşağı yapış). AppBar kaydı, görev çubuğu servisi ve kanca yok.
/// Sonuç konsola ve <c>out/dock-kip-degisimi.txt</c> dosyasına; uyumsuz adım varsa çıkış kodu 1.
/// </summary>
internal static class DockSwitchMeasure
{
    private struct Rc { public int L, T, R, B; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out Rc rect);

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hwnd, int msg, nint wParam, nint lParam);

    private const int WmDpiChanged = 0x02E0;

    public static void Run(string outDir)
    {
        var log = new List<string>();
        var primary = new Koy.Platform.Display.MonitorService().GetMonitors().FirstOrDefault(m => m.IsPrimary);
        log.Add($"birincil: {primary?.PixelWidth}x{primary?.PixelHeight} px, ölçek {primary?.DpiScaleX}");

        var failures = 0;
        foreach (var proximity in new[] { DockProximityMode.ReserveSpace, DockProximityMode.Dodge, DockProximityMode.DockDown })
        foreach (var withMonitor in new[] { true, false })
        {
            log.Add($"== {proximity}, {(withMonitor ? "hedef monitörlü (piksel yolu)" : "monitörsüz (DIP yolu)")}");
            var window = new DockWindow { DataContext = CreateViewModel(fullWidth: false, proximity) };
            if (withMonitor && primary is not null)
                window.SetTargetMonitor(primary);
            window.Show();
            Pump();
            failures += Report(log, window, "kapsül (yeni pencere)", expectFullWidth: false);

            var ownDpiEvents = 0;
            var bubbledDpiEvents = 0;
            window.AddHandler(Window.DpiChangedEvent, new DpiChangedEventHandler((_, e) =>
            {
                if (ReferenceEquals(e.OriginalSource, window))
                    ownDpiEvents++;
                else
                    bubbledDpiEvents++;
            }));

            window.SetViewModel(CreateViewModel(fullWidth: true, proximity));
            Pump();
            failures += Report(log, window, "kapsül → tam genişlik", expectFullWidth: true);

            window.SetViewModel(CreateViewModel(fullWidth: false, proximity));
            Pump();
            failures += Report(log, window, "tam genişlik → kapsül", expectFullWidth: false);

            window.SetViewModel(CreateViewModel(fullWidth: true, proximity));
            Pump();
            failures += Report(log, window, "kapsül → tam genişlik (2.)", expectFullWidth: true);

            // Pencerenin kendi DPI değişimi hâlâ yerleşimi tetiklemeli (DockWindow yalnız kendi kaynaklı olaya bakar).
            foreach (var dpi in new[] { 144, 96 })
            {
                SendDpiChanged(window, dpi);
                Pump();
            }
            failures += Report(log, window, "DPI 144 → 96 sonrası", expectFullWidth: true);
            log.Add($"   DpiChanged: pencerenin kendi {ownDpiEvents}, resimlerden kabarcık {bubbledDpiEvents}");
            if (ownDpiEvents == 0)
            {
                log.Add("   UYUMSUZ: pencerenin kendi DpiChanged olayı gelmedi");
                failures++;
            }

            window.Close();
            Pump();

            var fresh = new DockWindow { DataContext = CreateViewModel(fullWidth: true, proximity) };
            if (withMonitor && primary is not null)
                fresh.SetTargetMonitor(primary);
            fresh.Show();
            Pump();
            failures += Report(log, fresh, "tam genişlik (yeni pencere)", expectFullWidth: true);
            fresh.Close();
            Pump();
        }

        log.Add(failures == 0 ? "SONUÇ: uyumlu" : $"SONUÇ: {failures} uyumsuz adım");
        foreach (var line in log)
            Console.WriteLine(line);
        File.WriteAllLines(Path.Combine(outDir, "dock-kip-degisimi.txt"), log);
        if (failures > 0)
            Environment.ExitCode = 1;
    }

    /// <summary>WPF'in WM_DPICHANGED işleyicisi önerilen dikdörtgeni lParam'dan okur; pencerenin şimdiki dikdörtgeni verilir.</summary>
    private static void SendDpiChanged(Window window, int dpi)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        GetWindowRect(hwnd, out var rect);
        var buffer = Marshal.AllocHGlobal(Marshal.SizeOf<Rc>());
        try
        {
            Marshal.StructureToPtr(rect, buffer, false);
            SendMessage(hwnd, WmDpiChanged, dpi | (dpi << 16), buffer);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Win32 dikdörtgeni ile WPF düzenini karşılaştırır; uyuşmazsa 1 döner.</summary>
    private static int Report(List<string> log, DockWindow window, string step, bool expectFullWidth)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        GetWindowRect(hwnd, out var r);
        var dpi = VisualTreeHelper.GetDpi(window);
        var root = window.Content as FrameworkElement;
        var win32W = (r.R - r.L) / dpi.DpiScaleX;
        var win32H = (r.B - r.T) / dpi.DpiScaleY;
        var layoutOk = Math.Abs(win32W - window.ActualWidth) < 1 && Math.Abs(win32H - window.ActualHeight) < 1
            && root is not null && Math.Abs(root.ActualWidth - window.ActualWidth) < 1 && Math.Abs(root.ActualHeight - window.ActualHeight) < 1;
        var modeOk = (window.ViewModel?.IsFullWidthMode == true) == expectFullWidth;
        var ok = layoutOk && modeOk;
        log.Add($"{step}: win32 {r.R - r.L}x{r.B - r.T} px ({win32W:0.#}x{win32H:0.#} DIP)" +
                $" | WPF {window.ActualWidth:0.#}x{window.ActualHeight:0.#}, kök {root?.ActualWidth:0.#}x{root?.ActualHeight:0.#}" +
                $", SizeToContent {window.SizeToContent} → {(ok ? "uyumlu" : "UYUMSUZ")}");
        return ok ? 0 : 1;
    }

    private static DockViewModel CreateViewModel(bool fullWidth, DockProximityMode proximity)
    {
        var settings = new AppSettings
        {
            Dock = new DockSettings
            {
                Style = fullWidth ? DockStyleMode.FullWidth : DockStyleMode.FloatingCapsule,
                Proximity = proximity,
                Edge = DockEdge.Bottom,
                SmallTray = true,
                ShowFolders = true,
                ShowRecents = false,
            }
        };
        var vm = new DockViewModel(settings, DockFolderSnapshots.SharedController, new DockFolderSnapshots.FakeShellActionService(),
            trayService: new DockBarSnapshots.FakeTray());
        // Kurucunun kuyruğa attığı ilk eşitleme (boş denetleyici) bitsin, sonra sahte öğeler eklensin.
        Pump();
        vm.Items.Clear();
        foreach (var entry in DockBarSnapshots.BuildEntries(8))
            vm.Items.Add(entry);
        return vm;
    }

    private static void Pump()
    {
        for (var i = 0; i < 10; i++)
        {
            Thread.Sleep(30);
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }
    }
}
