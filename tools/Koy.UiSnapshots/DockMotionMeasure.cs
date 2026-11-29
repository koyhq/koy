using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Koy.App.Features.Dock;

namespace Koy.UiSnapshots;

/// <summary>
/// Dock hover ve açılış hareketinin işlemci ve bellek ölçümü (<c>--scene dock-grafit-olcum</c> / <c>dock-klasik-olcum</c>):
/// gerçek DockWindow ekranın altında gösterilir (yazılımla çizim, katmanlı pencere; AppBar kaydı ve görev çubuğu servisi
/// yok), sahte 8 uygulamayla. Yüzen adada simgelerin üstüne 13 kez gelinip ayrılır (Grafit: yükselme + etiket; klasik:
/// büyütme), Grafit'te kapalı uygulama zıplaması da ölçülür; sonra aynı pencerede tam genişlik hover. İşlemci süreç döngü
/// sayacıyla (tek çekirdekte kalibre), hareketin başından yay durana kadar; bellek özel çalışma kümesi. Her görünüm ayrı
/// süreçte ölçülmeli (bellek karşılaştırması). Sonuç <c>out/dock-&lt;görünüm&gt;-olcum.json</c>.
/// </summary>
internal static class DockMotionMeasure
{
    [DllImport("kernel32.dll")]
    private static extern bool QueryProcessCycleTime(nint process, out ulong cycles);

    [DllImport("kernel32.dll")]
    private static extern bool QueryThreadCycleTime(nint thread, out ulong cycles);

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentThread();

    private struct Rc { public int L, T, R, B; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out Rc rect);

    private static readonly System.Text.Json.JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    public static void Run(string outDir, bool graphite)
    {
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

        // Döngü → ms: tek çekirdekte 400 ms meşgul döngü (TSC sabit hızlı).
        double cyclesPerMs = 0;
        var calib = new Thread(() =>
        {
            QueryThreadCycleTime(GetCurrentThread(), out var c0);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var x = 0.0;
            while (sw.ElapsedMilliseconds < 400)
                x += Math.Sqrt(x + 1);
            QueryThreadCycleTime(GetCurrentThread(), out var c1);
            cyclesPerMs = (c1 - c0) / sw.Elapsed.TotalMilliseconds;
            GC.KeepAlive(x);
        });
        calib.Start();
        calib.Join();

        var handle = (nint)(-1);
        double CpuMs()
        {
            QueryProcessCycleTime(handle, out var c);
            return c / cyclesPerMs;
        }

        var vm = DockGraphiteSnapshots.CreateViewModel(fullWidth: false, tiles: true, graphite, music: false);
        var window = new DockWindow { DataContext = vm };
        // DockFeature gibi hedef monitör verilir (gerçek birincil ekran): pencere monitörün pikselleriyle yerleşir.
        var primary = new Koy.Platform.Display.MonitorService().GetMonitors().FirstOrDefault(m => m.IsPrimary);
        if (primary is not null)
            window.SetTargetMonitor(primary);
        // LayoutUpdated dağıtıcıdaki her düzen geçişinde gelir (hangi pencere olursa olsun).
        var layouts = 0;
        window.LayoutUpdated += (_, _) => layouts++;

        (double Ms, double Pct, int Frames) Animate(Action start)
        {
            var frames = 0;
            void Count(object? s, EventArgs e) => frames++;
            CompositionTarget.Rendering += Count;
            var c0 = CpuMs();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            start();
            Pump(TimeSpan.FromMilliseconds(30));
            var current = (DockViewModel)window.DataContext;
            while (current.IsAnimating && sw.ElapsedMilliseconds < 2000)
                Pump(TimeSpan.FromMilliseconds(5));
            var ms = sw.Elapsed.TotalMilliseconds;
            var cpu = CpuMs() - c0;
            CompositionTarget.Rendering -= Count;
            return (Math.Round(ms), Math.Round(cpu / ms * 100, 1), frames);
        }

        // Boşta: süreç ve UI iş parçacığı payı ayrı (UI dışı pay arka plan JIT / GC'dir, dock kodu değil), animasyon ve
        // düzen geçişi sayısı (ikisi de 0 olmalı).
        Dictionary<string, object> Idle(TimeSpan duration)
        {
            var model = (DockViewModel)window.DataContext;
            var animatingBefore = model.IsAnimating;
            layouts = 0;
            var c0 = CpuMs();
            QueryThreadCycleTime(GetCurrentThread(), out var u0);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Pump(duration);
            var ms = sw.Elapsed.TotalMilliseconds;
            QueryThreadCycleTime(GetCurrentThread(), out var u1);
            return new Dictionary<string, object>
            {
                ["cpuPct"] = Math.Round((CpuMs() - c0) / ms * 100, 2),
                ["uiThreadPct"] = Math.Round((u1 - u0) / cyclesPerMs / ms * 100, 2),
                ["animating"] = animatingBefore || model.IsAnimating,
                ["layouts"] = layouts,
            };
        }

        FrameworkElement Item(int index)
        {
            var list = FindItemsList(window) ?? throw new InvalidOperationException("Şerit bulunamadı");
            return list.ItemContainerGenerator.ContainerFromIndex(index) is ContentPresenter cp && VisualTreeHelper.GetChildrenCount(cp) > 0
                ? (FrameworkElement)VisualTreeHelper.GetChild(cp, 0)
                : throw new InvalidOperationException("Öğe bulunamadı");
        }

        List<(double, double, int)> HoverRounds(DockViewModel model)
        {
            var rounds = new List<(double, double, int)>();
            var apps = model.Items.Select((e, i) => (e, i)).Where(x => x.e is DockItemViewModel).Select(x => x.i).ToList();
            for (var r = 0; r < 13; r++)
            {
                var index = apps[r % apps.Count];
                var entry = model.Items[index];
                var element = Item(index);
                rounds.Add(Animate(() =>
                {
                    if (graphite)
                        model.Graphite.OnHover(entry.GraphiteMotion, entry.Title, element);
                    else
                        model.OnItemHover(index);
                }));
                Pump(TimeSpan.FromMilliseconds(200));
                rounds.Add(Animate(() =>
                {
                    if (graphite)
                        model.Graphite.OnHoverEnd(entry.GraphiteMotion);
                    else
                        model.OnHoverEnded();
                }));
                Pump(TimeSpan.FromMilliseconds(200));
            }

            return rounds;
        }

        window.Show();
        Pump(TimeSpan.FromSeconds(4));
        var results = new Dictionary<string, object>
        {
            ["look"] = graphite ? "grafit" : "klasik",
            ["cyclesPerMs"] = Math.Round(cyclesPerMs),
            ["refreshHz"] = Math.Round(1000.0 / Math.Max(1, MeasureFrameMs())),
            ["windowDip"] = new[] { Math.Round(window.ActualWidth), Math.Round(window.ActualHeight) },
        };
        results["idle"] = Idle(TimeSpan.FromSeconds(5));
        results["idlePrivateMb"] = PrivateMb();

        results["floatingHover"] = Summary(HoverRounds(vm));
        if (graphite)
        {
            var bounces = new List<(double, double, int)>();
            for (var r = 0; r < 13; r++)
            {
                var entry = vm.Items[2];
                bounces.Add(Animate(() => vm.Graphite.OnLaunch(entry.GraphiteMotion, isRunning: false)));
                Pump(TimeSpan.FromMilliseconds(200));
            }

            results["floatingBounce"] = Summary(bounces);
        }

        Pump(TimeSpan.FromSeconds(2));
        results["floatingAfterIdle"] = Idle(TimeSpan.FromSeconds(5));
        results["floatingPrivateMb"] = PrivateMb();

        // Tam genişlik: uygulamanın tam genişlikte açılışı gibi yeni pencere. Aynı pencerede SetViewModel ile yüzenden tam
        // genişliğe geçişte Win32 pencere doğru boyutlanıyor ama WPF düzeni kapsül boyutunda kalıyor (iki görünümde ortak,
        // bu dalın dışında bir hata); ölçüm onun yerine doğru boyuttaki şeridi ölçer.
        window.Close();
        vm.Dispose();
        var full = DockGraphiteSnapshots.CreateViewModel(fullWidth: true, tiles: true, graphite, music: true);
        window = new DockWindow { DataContext = full };
        if (primary is not null)
            window.SetTargetMonitor(primary);
        window.Show();
        Pump(TimeSpan.FromSeconds(3));
        GetWindowRect(new System.Windows.Interop.WindowInteropHelper(window).Handle, out var rc);
        results["fullWidthWindowDip"] = new[] { Math.Round(window.ActualWidth), Math.Round(window.ActualHeight) };
        results["fullWidthHwndPx"] = new[] { rc.R - rc.L, rc.B - rc.T };
        results["fullWidthHover"] = Summary(HoverRounds(full));
        Pump(TimeSpan.FromSeconds(3));
        results["afterIdle"] = Idle(TimeSpan.FromSeconds(5));
        results["afterPrivateMb"] = PrivateMb();
        // Toplanmamış çöpü ayırmak için: tam GC sonrası (kapanan yüzen pencere ve eski ViewModel'ler serbest kalır).
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Pump(TimeSpan.FromSeconds(1));
        results["afterGcPrivateMb"] = PrivateMb();
        results["heavyD3d"] = System.Diagnostics.Process.GetCurrentProcess().Modules.Cast<System.Diagnostics.ProcessModule>()
            .Select(m => m.ModuleName).Where(n => n.StartsWith("d3d9on12", StringComparison.OrdinalIgnoreCase) || n.StartsWith("d3d12", StringComparison.OrdinalIgnoreCase))
            .Distinct().ToArray();

        window.Close();
        full.Dispose();
        var json = System.Text.Json.JsonSerializer.Serialize(results, IndentedJson);
        File.WriteAllText(Path.Combine(outDir, "dock-" + (graphite ? "grafit" : "klasik") + "-olcum.json"), json);
        Console.WriteLine(json);
    }

    // İlk tur ısınma (JIT, ilk yerleşim): ortalamaya katılmaz.
    private static Dictionary<string, object> Summary(List<(double Ms, double Pct, int Frames)> list)
    {
        var warm = list.Skip(2).ToList();
        var sorted = warm.Select(x => x.Pct).OrderBy(x => x).ToList();
        return new Dictionary<string, object>
        {
            ["meanPct"] = Math.Round(warm.Sum(x => x.Pct * x.Ms) / Math.Max(1, warm.Sum(x => x.Ms)), 1),
            ["medianPct"] = sorted[sorted.Count / 2],
            ["p90Pct"] = sorted[(int)(sorted.Count * 0.9)],
            ["medianMs"] = warm.Select(x => x.Ms).OrderBy(x => x).ElementAt(warm.Count / 2),
            ["meanFps"] = Math.Round(warm.Average(x => x.Frames / (x.Ms / 1000)), 1),
            ["first"] = new[] { list[0].Ms, list[0].Pct },
        };
    }

    private static double PrivateMb() => Math.Round(Koy.Platform.Diagnostics.ProcessMemory.GetPrivateWorkingSetBytes() / 1048576.0, 1);

    private static void Pump(TimeSpan duration)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = duration };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    // Ekran yenileme aralığı (ms): 400 ms boyunca kare zamanlarının ortalama aralığı.
    private static double MeasureFrameMs()
    {
        var times = new List<TimeSpan>();
        void Tick(object? s, EventArgs e) => times.Add(((RenderingEventArgs)e).RenderingTime);
        CompositionTarget.Rendering += Tick;
        Pump(TimeSpan.FromMilliseconds(400));
        CompositionTarget.Rendering -= Tick;
        var distinct = times.Distinct().ToList();
        return distinct.Count < 2 ? 16.7 : (distinct[^1] - distinct[0]).TotalMilliseconds / (distinct.Count - 1);
    }

    private static ItemsControl? FindItemsList(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ItemsControl { Name: "DockItemsList", IsVisible: true } list)
                return list;
            if (FindItemsList(child) is { } found)
                return found;
        }

        return null;
    }
}
