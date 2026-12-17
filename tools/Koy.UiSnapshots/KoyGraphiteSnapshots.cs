using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Koy.App.Features.Settings;
using Koy.App.Features.Settings.Graphite;
using Koy.App.Resources;
using Koy.Core.Appearance;
using Koy.Core.Dock;
using Koy.Core.Notch;
using Koy.Core.Settings;

namespace Koy.UiSnapshots;

/// <summary>
/// 0.3 Koy penceresi (<c>--scene koy-grafit</c>): altı sayfa, Gelişmiş bölümleri açık, kartların üzerine gelinmiş
/// önizlemeler, rozetli arama, Hakkında › geliştirici listesi, Windows 10 düz.
/// <c>--scene koy-grafit-olcum</c>: gerçek KoyWindow ekranda, Gelişmiş aç/kapa, anahtar kayması
/// ve önizleme yaylarının işlemcisi, boşta işlemci ve bellek (DockMotionMeasure ile aynı yöntem).
/// </summary>
internal static class KoyGraphiteSnapshots
{
    private static readonly string[] PageNames = ["genel", "centik", "dock", "gorunum", "ekranlar-kisayollar", "hakkinda"];

    public static (KoyWindowViewModel Vm, KoyWindow Window, string Temp) Create(MaterialLevel material)
    {
        var temp = Path.Combine(Path.GetTempPath(), "koy-uisnap-grafit-" + Guid.NewGuid().ToString("N") + ".json");
        new SettingsStore(temp).Save(new AppSettings
        {
            General = new GeneralSettings { FirstRunCompleted = true },
            Appearance = new AppearanceSettings { Material = material },
        });
        var vm = new KoyWindowViewModel(new SettingsStore(temp));
        return (vm, new KoyWindow(vm), temp);
    }

    public static void Render(string outDir, string prefix, string theme, MaterialLevel material, Action<FrameworkElement, double, double, string> render)
    {
        var (vm, win, temp) = Create(material);
        try
        {
            if (win.FindName("ContentScrollViewer") is ScrollViewer sv)
                sv.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            var root = (FrameworkElement)win.Content;
            root.Measure(new Size(880, double.PositiveInfinity));
            string Name(string n) => Path.Combine(outDir, $"{prefix}-{theme}-koy-grafit-{n}.png");
            // Gösterilmeyen pencerede düzen kuyruğu kendiliğinden işlenmez: açılan bölümün boyu köke yansısın diye önce işlenir.
            void Shot(string n)
            {
                root.UpdateLayout();
                render(root, 880, 680, Name(n));
            }
            var g = win.Graphite;

            for (var i = 0; i < KoyWindowGraphite.Order.Count; i++)
            {
                vm.SelectPage(KoyWindowGraphite.PrimaryIndex(KoyWindowGraphite.Order[i]));
                Shot(PageNames[i]);
            }

            // Ana sayfadaki iki bağlantı artık farklı konuları açar.
            vm.SelectPage(KoyWindowPageIndex.Notch);
            vm.SelectSubTab(KoyWindowPageIndex.Notch, KoyWindowViewModel.NotchPanelsSubTab);
            g.RevealSubTabs(KoyWindowPageIndex.Notch, "WeatherHeader");
            root.UpdateLayout();
            render(root, 880, 1500, Name("centik-hava"));
            g.Expanders.Single(e => e.TitleKey == "WeatherHeader").Collapse(animate: false);
            g.RevealSubTabs(KoyWindowPageIndex.Notch, "HomeCardSectionTitle");
            root.UpdateLayout();
            render(root, 880, 1300, Name("centik-derin-baglanti"));

            g.Expanders.Single(e => e.TitleKey == "SubTabNotchPanels").Collapse(animate: false);
            // İlk konu açık.
            foreach (var (page, name) in new[] { (KoyWindowPageIndex.General, "genel"), (KoyWindowPageIndex.Notch, "centik"), (KoyWindowPageIndex.Dock, "dock"), (KoyWindowPageIndex.Appearance, "gorunum") })
            {
                vm.SelectPage(page);
                var expander = g.Expanders.First(e => IsInPage(win, e, page));
                expander.Expand(animate: false);
                Shot(name + "-gelismis");
                expander.Collapse(animate: false);
            }

            // Üzerine gelinmiş kartlar: önizleme seçim yapılmadan değişir.
            vm.SelectPage(KoyWindowPageIndex.Notch);
            var notch = (NotchPageTop)g.Tops.First(t => t is NotchPageTop);
            notch.SimulateHover(2, IdleDisplayMode.RingClockDay);
            Shot("centik-uzerine-halka");
            notch.SimulateHover(2, null);
            // Kapalı arka plan kartı denenir.
            notch.SimulateHover(1, NotchCollapsedBackground.Ambient);
            Shot("centik-uzerine-ambiyans");
            notch.SimulateHover(1, null);

            vm.SelectPage(KoyWindowPageIndex.Dock);
            var dock = (DockPageTop)g.Tops.First(t => t is DockPageTop);
            foreach (var (mode, n) in new[] { (DockProximityMode.ReserveSpace, "yer-ayir"), (DockProximityMode.Dodge, "cekil"), (DockProximityMode.AlwaysFloating, "hep-havada") })
            {
                dock.SimulateHover(1, mode);
                Shot("dock-uzerine-" + n);
            }
            dock.SimulateHover(1, null);
            dock.SimulateHover(0, DockStyleMode.FullWidth);
            Shot("dock-uzerine-tam");
            dock.SimulateHover(0, null);

            vm.SelectPage(KoyWindowPageIndex.Appearance);
            var look = (AppearancePageTop)g.Tops.First(t => t is AppearancePageTop);
            look.SimulateHover(0, AppTheme.Light);
            look.SimulateHover(1, MaterialLevel.Glass);
            Shot("gorunum-uzerine-acik-cam");
            look.SimulateHover(0, null);
            look.SimulateHover(1, null);
            look.Preview.Flat = true;
            Shot("gorunum-win10-onizleme");
            look.Preview.Flat = false;

            // Arama: sonuçlar içerik alanında, sayfa rozetiyle.
            vm.SettingsSearchQuery = Strings.Get("HideWindowsTaskbarTitle");
            Shot("arama");
            vm.SettingsSearchQuery = Strings.Get("ProxAlwaysHidden");
            Shot("arama-kart");
            vm.SettingsSearchQuery = "zzzz";
            Shot("arama-sonucsuz");
            vm.SettingsSearchQuery = "";

            // Windows 10: ışık ve gölge çizgisi yok, düz ton (renkler yeniden yazılır).
            var build = KoyGraphiteResources.OsBuild;
            KoyGraphiteResources.OsBuild = 19045;
            KoyGraphiteResources.Apply(win);
            vm.SelectPage(KoyWindowPageIndex.Notch);
            Shot("win10-centik");
            vm.SelectPage(KoyWindowPageIndex.Appearance);
            Shot("win10-gorunum");
            KoyGraphiteResources.OsBuild = build;
            KoyGraphiteResources.Apply(win);

            // Geliştirici kipi: Hakkında'nın altında açılır Gelişmiş listesi.
            vm.DeveloperMode = true;
            vm.SelectPage(KoyWindowPageIndex.About);
            g = win.Graphite;
            g.Expanders.Last().Expand(animate: false);
            Shot("hakkinda-gelismis");
        }
        finally
        {
            try { File.Delete(temp); } catch (IOException) { }
        }

        RenderChangedOnly(outDir, prefix, theme, material, render);
    }

    /// <summary>
    /// "Yalnız değişenler": hızlı kartta da duran Görev çubuğu ve Pil tasarrufu satırları Genel'de çift olduğu için gizlidir;
    /// süzgeç açıkken hızlı kart da gizlenir, değişmişlerse bu satırlar görünmeli (<c>koy-grafit-yalniz-degisenler</c>).
    /// </summary>
    private static void RenderChangedOnly(string outDir, string prefix, string theme, MaterialLevel material, Action<FrameworkElement, double, double, string> render)
    {
        var temp = Path.Combine(Path.GetTempPath(), "koy-uisnap-grafit-" + Guid.NewGuid().ToString("N") + ".json");
        new SettingsStore(temp).Save(new AppSettings
        {
            General = new GeneralSettings { FirstRunCompleted = true },
            Dock = new DockSettings { HideWindowsTaskbar = false },
            Appearance = new AppearanceSettings { Material = material, BatterySaverReduceMotion = false },
        });
        try
        {
            var vm = new KoyWindowViewModel(new SettingsStore(temp));
            var win = new KoyWindow(vm);
            if (win.FindName("ContentScrollViewer") is ScrollViewer sv)
                sv.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            var root = (FrameworkElement)win.Content;
            root.Measure(new Size(880, double.PositiveInfinity));
            vm.SelectPage(KoyWindowPageIndex.General);
            vm.ShowChangedOnly = true;
            root.UpdateLayout();
            render(root, 880, 680, Path.Combine(outDir, $"{prefix}-{theme}-koy-grafit-yalniz-degisenler.png"));
        }
        finally
        {
            try { File.Delete(temp); } catch (IOException) { }
        }
    }

    private static bool IsInPage(KoyWindow win, DependencyObject element, int page)
    {
        var host = (Panel)win.FindName("PagesHost");
        for (DependencyObject? d = element; d is not null; d = LogicalTreeHelper.GetParent(d))
        {
            if (d == host.Children[page])
                return true;
        }
        return false;
    }

    // ---- Ölçüm ----

    [DllImport("kernel32.dll")]
    private static extern bool QueryProcessCycleTime(nint process, out ulong cycles);

    [DllImport("kernel32.dll")]
    private static extern bool QueryThreadCycleTime(nint thread, out ulong cycles);

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentThread();

    private static readonly System.Text.Json.JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    public static void Measure(string outDir)
    {
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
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
        double CpuMs()
        {
            QueryProcessCycleTime(-1, out var c);
            return c / cyclesPerMs;
        }

        var (vm, win, temp) = Create(MaterialLevel.Solid);
        var layouts = 0;
        win.LayoutUpdated += (_, _) => layouts++;

        (double Ms, double Pct, int Frames) Animate(Action start)
        {
            var f0 = KoyGraphiteMotion.Frames;
            var c0 = CpuMs();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            start();
            Pump(TimeSpan.FromMilliseconds(30));
            while (KoyGraphiteMotion.IsRunning && sw.ElapsedMilliseconds < 2000)
                Pump(TimeSpan.FromMilliseconds(5));
            var ms = sw.Elapsed.TotalMilliseconds;
            var cpu = CpuMs() - c0;
            return (Math.Round(ms), Math.Round(cpu / ms * 100, 1), (int)(KoyGraphiteMotion.Frames - f0));
        }

        Dictionary<string, object> Idle(TimeSpan duration)
        {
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
                ["animating"] = KoyGraphiteMotion.IsRunning,
                ["layouts"] = layouts,
            };
        }

        try
        {
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            win.Left = 40;
            win.Top = 40;
            vm.SelectPage(KoyWindowPageIndex.Notch);
            win.Show();
            Pump(TimeSpan.FromSeconds(4));

            var results = new Dictionary<string, object>
            {
                ["look"] = "grafit",
                ["cyclesPerMs"] = Math.Round(cyclesPerMs),
                ["windowDip"] = new[] { Math.Round(win.ActualWidth), Math.Round(win.ActualHeight) },
            };
            results["idle"] = Idle(TimeSpan.FromSeconds(5));
            results["idlePrivateMb"] = PrivateMb();

            {
                var g = win.Graphite;
                var expander = g.Expanders.First(e => IsInPage(win, e, KoyWindowPageIndex.Notch));
                var rounds = new List<(double, double, int)>();
                for (var r = 0; r < 8; r++)
                {
                    rounds.Add(Animate(() => expander.Expand(animate: true)));
                    Pump(TimeSpan.FromMilliseconds(250));
                    rounds.Add(Animate(() => expander.Collapse(animate: true)));
                    Pump(TimeSpan.FromMilliseconds(250));
                }
                results["advancedOpenClose"] = Summary(rounds);

                var notch = (NotchPageTop)g.Tops.First(t => t is NotchPageTop);
                var hovers = new List<(double, double, int)>();
                var modes = new[] { IdleDisplayMode.ClockOnly, IdleDisplayMode.RingClockDay, IdleDisplayMode.Nothing };
                for (var r = 0; r < 12; r++)
                {
                    hovers.Add(Animate(() => notch.SimulateHover(2, modes[r % modes.Length])));
                    Pump(TimeSpan.FromMilliseconds(150));
                    hovers.Add(Animate(() => notch.SimulateHover(2, null)));
                    Pump(TimeSpan.FromMilliseconds(150));
                }
                results["notchPreviewHover"] = Summary(hovers);

                vm.SelectPage(KoyWindowPageIndex.Dock);
                Pump(TimeSpan.FromSeconds(1));
                var dock = (DockPageTop)g.Tops.First(t => t is DockPageTop);
                var dockHovers = new List<(double, double, int)>();
                var prox = new object[] { DockProximityMode.Dodge, DockStyleMode.FullWidth, DockProximityMode.AlwaysFloating };
                for (var r = 0; r < 12; r++)
                {
                    var value = prox[r % prox.Length];
                    var group = value is DockStyleMode ? 0 : 1;
                    dockHovers.Add(Animate(() => dock.SimulateHover(group, value)));
                    Pump(TimeSpan.FromMilliseconds(150));
                    dockHovers.Add(Animate(() => dock.SimulateHover(group, null)));
                    Pump(TimeSpan.FromMilliseconds(150));
                }
                results["dockPreviewHover"] = Summary(dockHovers);

                // Anahtar kayması: şablondaki düğmenin KnobOn özelliği çevrilir (ayar değişmez, yalnız hareket).
                var knob = FindKnob(win) ?? throw new InvalidOperationException("Anahtar bulunamadı");
                var flips = new List<(double, double, int)>();
                for (var r = 0; r < 12; r++)
                {
                    var on = !Motion.GetKnobOn(knob);
                    flips.Add(Animate(() => Motion.SetKnobOn(knob, on)));
                    Pump(TimeSpan.FromMilliseconds(150));
                }
                results["toggleKnob"] = Summary(flips);
            }

            Pump(TimeSpan.FromSeconds(2));
            results["afterIdle"] = Idle(TimeSpan.FromSeconds(5));
            results["afterPrivateMb"] = PrivateMb();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Pump(TimeSpan.FromSeconds(1));
            results["afterGcPrivateMb"] = PrivateMb();
            results["heavyD3d"] = System.Diagnostics.Process.GetCurrentProcess().Modules.Cast<System.Diagnostics.ProcessModule>()
                .Select(m => m.ModuleName).Where(n => n.StartsWith("d3d9on12", StringComparison.OrdinalIgnoreCase) || n.StartsWith("d3d12", StringComparison.OrdinalIgnoreCase))
                .Distinct().ToArray();

            var json = System.Text.Json.JsonSerializer.Serialize(results, IndentedJson);
            File.WriteAllText(Path.Combine(outDir, "koy-grafit-olcum.json"), json);
            Console.WriteLine(json);
        }
        finally
        {
            win.Hide();
            try { File.Delete(temp); } catch (IOException) { }
        }
    }

    private static UIElement? FindKnob(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement { Name: "knobHost", IsVisible: true } knob)
                return knob;
            if (FindKnob(child) is { } found)
                return found;
        }
        return null;
    }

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
}
