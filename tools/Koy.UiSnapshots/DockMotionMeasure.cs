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

    public static void Run(string outDir)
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

        var vm = DockGraphiteSnapshots.CreateViewModel(fullWidth: false, tiles: true, music: false);
        var window = new DockWindow { DataContext = vm };
        // DockFeature gibi hedef monitör verilir (gerçek birincil ekran): pencere monitörün pikselleriyle yerleşir.
        var primary = new Koy.Platform.Display.MonitorService().GetMonitors().FirstOrDefault(m => m.IsPrimary);
        if (primary is not null)
            window.SetTargetMonitor(primary);
        // LayoutUpdated dağıtıcıdaki her düzen geçişinde gelir (hangi pencere olursa olsun).
        var layouts = 0;
        window.LayoutUpdated += (_, _) => layouts++;

        // Kare aralığı (takılma): izlenen özelliğin her değişiminin zamanı. Ekranda görünen adım hızı ve en uzun boşluk.
        var stepTimes = new List<double>();
        var pacingClock = System.Diagnostics.Stopwatch.StartNew();
        System.ComponentModel.PropertyChangedEventHandler? tracker = null;
        void Track(System.ComponentModel.INotifyPropertyChanged source, params string[] names)
        {
            tracker = (_, e) =>
            {
                if (names.Contains(e.PropertyName))
                {
                    var now = pacingClock.Elapsed.TotalMilliseconds;
                    if (stepTimes.Count == 0 || now - stepTimes[^1] > 0.5)
                        stepTimes.Add(now);
                }
            };
            source.PropertyChanged += tracker;
        }

        void Untrack(System.ComponentModel.INotifyPropertyChanged source)
        {
            if (tracker is not null)
                source.PropertyChanged -= tracker;
            tracker = null;
        }

        var pacing = new List<double>();
        var rawTimes = new List<double>();
        var rawGaps = new List<double>();
        void Collect()
        {
            for (var i = 1; i < stepTimes.Count; i++)
                pacing.Add(stepTimes[i] - stepTimes[i - 1]);
            stepTimes.Clear();
            for (var i = 1; i < rawTimes.Count; i++)
                rawGaps.Add(rawTimes[i] - rawTimes[i - 1]);
            rawTimes.Clear();
        }

        Dictionary<string, object> Pacing()
        {
            var sorted = pacing.OrderBy(x => x).ToList();
            var result = sorted.Count == 0
                ? new Dictionary<string, object> { ["steps"] = 0 }
                : new Dictionary<string, object>
                {
                    ["steps"] = sorted.Count,
                    ["stepFps"] = Math.Round(1000 / sorted.Average(), 1),
                    ["p50Ms"] = Math.Round(sorted[sorted.Count / 2], 1),
                    ["p90Ms"] = Math.Round(sorted[(int)(sorted.Count * 0.9)], 1),
                    ["maxMs"] = Math.Round(sorted[^1], 1),
                    // Aralığın ortancadan %40'tan çok sapması: göze takılan düzensiz kare.
                    ["unevenPct"] = Math.Round(100.0 * sorted.Count(x => Math.Abs(x - sorted[sorted.Count / 2]) > sorted[sorted.Count / 2] * 0.4) / sorted.Count, 1),
                };
            pacing.Clear();
            if (rawGaps.Count > 0)
            {
                var raw = rawGaps.OrderBy(x => x).ToList();
                result["renderingFps"] = Math.Round(1000 / raw.Average(), 1);
                result["renderingP10Ms"] = Math.Round(raw[raw.Count / 10], 1);
                result["renderingP50Ms"] = Math.Round(raw[raw.Count / 2], 1);
                result["renderingP90Ms"] = Math.Round(raw[(int)(raw.Count * 0.9)], 1);
                // Kaba dağılım: 1 ms'lik kovalar, en sık 6.
                result["renderingHist"] = raw.GroupBy(x => Math.Round(x)).OrderByDescending(g => g.Count()).Take(6)
                    .Select(g => $"{g.Key}ms:{g.Count()}").ToArray();
            }

            rawGaps.Clear();
            return result;
        }

        (double Ms, double Pct, int Frames) Animate(Action start)
        {
            var frames = 0;
            void Count(object? s, EventArgs e)
            {
                frames++;
                var t = ((RenderingEventArgs)e).RenderingTime.TotalMilliseconds;
                if (rawTimes.Count == 0 || t != rawTimes[^1])
                    rawTimes.Add(t);
            }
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
                Track(entry.GraphiteMotion, nameof(DockGraphiteMotion.LiftY), nameof(DockGraphiteMotion.LiftX));
                rounds.Add(Animate(() => model.Graphite.OnHover(entry.GraphiteMotion, entry.Title, element)));
                Untrack(entry.GraphiteMotion);
                Collect();
                Pump(TimeSpan.FromMilliseconds(200));
                Track(entry.GraphiteMotion, nameof(DockGraphiteMotion.LiftY), nameof(DockGraphiteMotion.LiftX));
                rounds.Add(Animate(() => model.Graphite.OnHoverEnd(entry.GraphiteMotion)));
                Untrack(entry.GraphiteMotion);
                Collect();
                Pump(TimeSpan.FromMilliseconds(200));
            }

            return rounds;
        }

        // Gizlen / görün: büyütülmüş ya da tam ekran pencere öne gelir, sonra çekilir (dock kayarak iner ve çıkar).
        List<(double, double, int)> HideShowRounds(DockViewModel model, bool fullscreen)
        {
            var rounds = new List<(double, double, int)>();
            var bounds = primary?.Bounds ?? new Koy.Core.Shell.WindowRect(0, 0, 1920, 1080);
            var small = new Koy.Core.Shell.WindowRect(bounds.Left + 100, bounds.Top + 100, bounds.Left + 600, bounds.Top + 500);
            for (var r = 0; r < 8; r++)
            {
                Track(model, nameof(DockViewModel.TranslationY), nameof(DockViewModel.TranslationX), nameof(DockViewModel.Opacity));
                rounds.Add(Animate(() => model.UpdateForegroundWindow(bounds, isMaximized: true, isFullscreen: fullscreen)));
                Collect();
                Pump(TimeSpan.FromMilliseconds(250));
                rounds.Add(Animate(() => model.UpdateForegroundWindow(small, isMaximized: false)));
                Untrack(model);
                Collect();
                Pump(TimeSpan.FromMilliseconds(250));
            }

            return rounds;
        }

        // Tam genişlikte etkin uygulama değişimi: gösterge çizgisi ve ad hapı (yerleşim her karede değişir).
        List<(double, double, int)> ActivateRounds(DockViewModel model)
        {
            var rounds = new List<(double, double, int)>();
            var apps = model.Items.OfType<DockItemViewModel>().ToList();
            for (var r = 0; r < 10; r++)
            {
                var next = apps[r % apps.Count];
                Track(next.GraphiteMotion, nameof(DockGraphiteMotion.ActiveProgress));
                rounds.Add(Animate(() =>
                {
                    foreach (var app in apps)
                    {
                        app.IsRunning = true;
                        app.IsActive = ReferenceEquals(app, next);
                    }
                }));
                Untrack(next.GraphiteMotion);
                Collect();
                Pump(TimeSpan.FromMilliseconds(200));
            }

            return rounds;
        }

        window.Show();
        Pump(TimeSpan.FromSeconds(4));
        var results = new Dictionary<string, object>
        {
            ["look"] = "grafit",
            ["cyclesPerMs"] = Math.Round(cyclesPerMs),
            ["refreshHz"] = Math.Round(1000.0 / Math.Max(1, MeasureFrameMs())),
            ["windowDip"] = new[] { Math.Round(window.ActualWidth), Math.Round(window.ActualHeight) },
        };
        results["idle"] = Idle(TimeSpan.FromSeconds(5));
        results["idlePrivateMb"] = PrivateMb();

        results["floatingHover"] = Summary(HoverRounds(vm));
        results["floatingHoverPacing"] = Pacing();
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
        {
            window.Close();
            vm.Dispose();
            vm = DockGraphiteSnapshots.CreateViewModel(fullWidth: false, tiles: true, music: false, proximity: Koy.Core.Dock.DockProximityMode.Dodge);
            window = new DockWindow { DataContext = vm };
            if (primary is not null)
                window.SetTargetMonitor(primary);
            window.Show();
            Pump(TimeSpan.FromSeconds(2));
            results["floatingDodgeHideShow"] = Summary(HideShowRounds(vm, fullscreen: false));
            results["floatingDodgeHideShowPacing"] = Pacing();
        }
        results["floatingPrivateMb"] = PrivateMb();

        // Tam genişlik: uygulamanın tam genişlikte açılışı gibi yeni pencere. Aynı pencerede SetViewModel ile yüzenden tam
        // genişliğe geçişte Win32 pencere doğru boyutlanıyor ama WPF düzeni kapsül boyutunda kalıyor (iki görünümde ortak,
        // bu dalın dışında bir hata); ölçüm onun yerine doğru boyuttaki şeridi ölçer.
        window.Close();
        vm.Dispose();
        var full = DockGraphiteSnapshots.CreateViewModel(fullWidth: true, tiles: true, music: true);
        window = new DockWindow { DataContext = full };
        if (primary is not null)
            window.SetTargetMonitor(primary);
        window.Show();
        Pump(TimeSpan.FromSeconds(3));
        GetWindowRect(new System.Windows.Interop.WindowInteropHelper(window).Handle, out var rc);
        results["fullWidthWindowDip"] = new[] { Math.Round(window.ActualWidth), Math.Round(window.ActualHeight) };
        results["fullWidthHwndPx"] = new[] { rc.R - rc.L, rc.B - rc.T };
        results["fullWidthHover"] = Summary(HoverRounds(full));
        results["fullWidthHoverPacing"] = Pacing();
        results["fullWidthActivate"] = Summary(ActivateRounds(full));
        results["fullWidthActivatePacing"] = Pacing();
        results["fullWidthFullscreenHideShow"] = Summary(HideShowRounds(full, fullscreen: true));
        results["fullWidthFullscreenHideShowPacing"] = Pacing();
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
        File.WriteAllText(Path.Combine(outDir, "dock-grafit-olcum.json"), json);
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
