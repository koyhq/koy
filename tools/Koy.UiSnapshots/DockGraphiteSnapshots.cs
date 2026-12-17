using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Koy.App.Features.Dock;
using Koy.Core.Display;
using Koy.Core.Dock;
using Koy.Core.Settings;
using Koy.Core.Shell;

namespace Koy.UiSnapshots;

/// <summary>
/// 0.3 Grafit Ada dock'u (<c>--scene dock-grafit</c>): gerçek DockGraphiteIsland / DockGraphiteBar XAML'i sahte verilerle,
/// D2 (grup karoları) ve D1 (tek ada), yüzen ve tam genişlik; hover (yükselme + etiket), açılış zıplamasının tepesi,
/// gösterge uzarken ara kare, müzik var/yok ve Windows 10 düz görünüm. Dosya adı: dockgrafit-{d2|d1|win10}-{durum}.
/// Etiket gerçekte ayrı açılır pencerede; burada aynı parça (DockGraphiteLabel.CreateTile) hedefin üstüne yerleştirilir.
/// </summary>
internal static class DockGraphiteSnapshots
{
    private static bool English => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";

    private static readonly DisplayMonitor Monitor = new(
        "snap", "Snapshot", new WindowRect(0, 0, 1280, 720), new WindowRect(0, 0, 1280, 720), true);

    public static void Render(string outDir, string prefix, string theme, Action<FrameworkElement, double, double, string> renderElement)
    {
        foreach (var (tiles, d) in new[] { (true, "d2"), (false, "d1") })
        {
            Shoot(outDir, prefix, theme, $"dockgrafit-{d}-yuzen", renderElement, fullWidth: false, tiles);
            Shoot(outDir, prefix, theme, $"dockgrafit-{d}-yer-ayir", renderElement, fullWidth: false, tiles, proximity: DockProximityMode.ReserveSpace);
            Shoot(outDir, prefix, theme, $"dockgrafit-{d}-yer-ayir-hover", renderElement, fullWidth: false, tiles, hoverIndex: 0, proximity: DockProximityMode.ReserveSpace);
            Shoot(outDir, prefix, theme, $"dockgrafit-{d}-yuzen-hover", renderElement, fullWidth: false, tiles, hoverIndex: 0);
            Shoot(outDir, prefix, theme, $"dockgrafit-{d}-yuzen-zipla", renderElement, fullWidth: false, tiles, bounceIndex: 2);
            Shoot(outDir, prefix, theme, $"dockgrafit-{d}-yuzen-cizgi-uzuyor", renderElement, fullWidth: false, tiles, activateIndex: 0);
            Shoot(outDir, prefix, theme, $"dockgrafit-{d}-tam", renderElement, fullWidth: true, tiles, music: true);
            Shoot(outDir, prefix, theme, $"dockgrafit-{d}-tam-hover", renderElement, fullWidth: true, tiles, music: true, hoverIndex: 3);
            Shoot(outDir, prefix, theme, $"dockgrafit-{d}-tam-muziksiz", renderElement, fullWidth: true, tiles, music: false);
            Shoot(outDir, prefix, theme, $"dockgrafit-{d}-tam-hap-aciliyor", renderElement, fullWidth: true, tiles, music: true, activateIndex: 0);
        }

        // Windows 10: derinlik (ışık, gölge çizgisi, kapak sızıntısı) yok, düz renk.
        var build = DockGraphiteResources.OsBuild;
        DockGraphiteResources.OsBuild = 19045;
        try
        {
            Shoot(outDir, prefix, theme, "dockgrafit-win10-yuzen", renderElement, fullWidth: false, tiles: true);
            Shoot(outDir, prefix, theme, "dockgrafit-win10-tam", renderElement, fullWidth: true, tiles: true, music: true);
        }
        finally
        {
            DockGraphiteResources.OsBuild = build;
        }
    }

    internal static DockViewModel CreateViewModel(bool fullWidth, bool tiles, bool music, int appCount = 8,
        DockProximityMode proximity = DockProximityMode.AlwaysFloating)
    {
        var settings = new AppSettings
        {
            Dock = new DockSettings
            {
                Style = fullWidth ? DockStyleMode.FullWidth : DockStyleMode.FloatingCapsule,
                // Yüzen ada "Hep havada"da; varsayılan "Yer ayır"da ada kenara yapışır (ayrı kare).
                Proximity = proximity,
                GraphiteTiles = tiles,
                ShowFolders = true,
                ShowRecents = false,
                SmallTray = true,
            },
            Appearance = new AppearanceSettings { Material = Program.Material },
        };

        var status = fullWidth
            ? new DockStatusViewModel(new DockBarSnapshots.SnapshotNetwork(), new FakeAudio(), new FakePower(100, ac: true),
                new DockFolderSnapshots.FakeShellActionService(), new DockBarSnapshots.SnapshotFocus(false))
            : null;
        var tray = fullWidth
            ? (Koy.Core.Tray.ITrayService)new DockBarSnapshots.SnapshotTray(true)
            : new DockBarSnapshots.FakeTray();
        if (fullWidth)
            settings.Dock.NewTrayIconVisibility = Koy.Core.Tray.TrayIconVisibility.Shown;

        var vm = new DockViewModel(settings, DockFolderSnapshots.SharedController, new DockFolderSnapshots.FakeShellActionService(),
            status: status, trayService: tray);
        DockBarSnapshots.Pump();
        vm.Items.Clear();
        foreach (var entry in DockBarSnapshots.BuildEntries(appCount))
            vm.Items.Add(entry);
        vm.SetMonitor(Monitor);

        if (music)
        {
            vm.HasNowPlaying = true;
            vm.NowPlayingTitle = English ? "Night Road" : "Gece Yolu";
            vm.NowPlayingArtist = English ? "Sample Artist" : "Örnek Sanatçı";
            vm.NowPlayingCover = SampleCover();
        }

        return vm;
    }

    internal static void RenderPress(string outDir, string prefix, string theme, Action<FrameworkElement, double, double, string> renderElement)
    {
        foreach (var (fullWidth, layout) in new[] { (true, "tam-genislik"), (false, "kapsul") })
        {
            Shoot(outDir, prefix, theme, $"dockbar-{layout}-basili", renderElement, fullWidth, tiles: true, pressFolder: false);
            Shoot(outDir, prefix, theme, $"dockbar-{layout}-klasor-basili", renderElement, fullWidth, tiles: true, pressFolder: true);
        }
    }

    private static void Shoot(
        string outDir, string prefix, string theme, string name, Action<FrameworkElement, double, double, string> renderElement,
        bool fullWidth, bool tiles, bool music = false, int hoverIndex = -1, int bounceIndex = -1, int activateIndex = -1,
        DockProximityMode proximity = DockProximityMode.AlwaysFloating, bool? pressFolder = null)
    {
        var vm = CreateViewModel(fullWidth, tiles, music, proximity: proximity);
        FrameworkElement view = fullWidth ? new DockGraphiteBar() : new DockGraphiteIsland { HorizontalAlignment = HorizontalAlignment.Center };
        view.VerticalAlignment = VerticalAlignment.Bottom;

        // Sıcak duvar kağıdı (tasarımdaki "sicak"); üstte etiket için yer.
        var width = fullWidth ? Monitor.WidthDip : 760;
        var height = 150.0;
        var host = new Grid
        {
            Width = width,
            Height = height,
            DataContext = vm,
            ClipToBounds = true,
            Background = new RadialGradientBrush(
                [new GradientStop(Color.FromRgb(0x5A, 0x3A, 0x22), 0), new GradientStop(Color.FromRgb(0x2A, 0x1E, 0x18), 0.45), new GradientStop(Color.FromRgb(0x0F, 0x0D, 0x0C), 1)])
            { Center = new Point(0.3, 1), GradientOrigin = new Point(0.3, 1), RadiusX = 1.2, RadiusY = 1 },
        };
        DockGraphiteResources.Apply(host.Resources, enabled: true, tiles);
        host.Children.Add(view);
        var overlay = new Canvas { IsHitTestVisible = false };
        host.Children.Add(overlay);
        Layout(host, width, height);

        if (pressFolder is bool folder)
            DockPressCheck.Run(vm, folder ? vm.Items.OfType<DockFolderViewModel>().First() : vm.Items[1]);

        var list = FindList(view);
        FrameworkElement? Container(int index) =>
            list?.ItemContainerGenerator.ContainerFromIndex(index) is ContentPresenter cp && VisualTreeHelper.GetChildrenCount(cp) > 0
                ? VisualTreeHelper.GetChild(cp, 0) as FrameworkElement
                : null;

        if (activateIndex >= 0 && vm.Items[activateIndex] is DockItemViewModel activating)
        {
            // Etkin uygulama değişti: gösterge noktadan çizgiye, tam genişlikte hap adıyla açılırken 120 ms sonraki kare.
            foreach (var item in vm.Items.OfType<DockItemViewModel>())
                item.IsActive = false;
            vm.Graphite.Step(2);
            activating.IsActive = true;
            vm.Graphite.Step(0.12);
        }

        if (bounceIndex >= 0 && vm.Items[bounceIndex] is DockItemViewModel closed)
        {
            // Zıplamanın tepesi (540 ms'nin %42'si).
            vm.Graphite.OnLaunch(closed.GraphiteMotion, isRunning: false);
            vm.Graphite.Step(DockGraphite.BounceSeconds * DockGraphite.BouncePeakAt);
        }

        if (hoverIndex >= 0 && Container(hoverIndex) is { } target && vm.Items[hoverIndex] is { } hovered)
        {
            vm.Graphite.OnHover(hovered.GraphiteMotion, hovered.Title, target);
            vm.Graphite.Step(1);
            Layout(host, width, height);

            var label = DockGraphiteLabel.CreateTile(host);
            overlay.Children.Add(label);
            Layout(host, width, height);
            var top = target.TranslatePoint(new Point(target.ActualWidth / 2, 0), host);
            Canvas.SetLeft(label, top.X - label.ActualWidth / 2);
            Canvas.SetTop(label, top.Y - vm.Graphite.LabelGap - label.ActualHeight + NotchShadow);
        }

        Layout(host, width, height);
        renderElement(host, width, height, Path.Combine(outDir, $"{prefix}-{theme}-{name}.png"));
        vm.Dispose();
    }

    // Etiket parçasının alt payı (gölge çizgisi için 2 DIP): yerleşimde düşülür.
    private const double NotchShadow = Koy.App.Features.Notch.NotchLook.ShadowOffset;

    private static void Layout(FrameworkElement host, double width, double height)
    {
        for (var i = 0; i < 2; i++)
        {
            host.Measure(new Size(width, height));
            host.Arrange(new Rect(0, 0, width, height));
            host.UpdateLayout();
            DockBarSnapshots.Pump();
        }
    }

    private static ItemsControl? FindList(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ItemsControl { Name: "DockItemsList" } list)
                return list;
            if (FindList(child) is { } found)
                return found;
        }

        return null;
    }

    // Turuncudan pembeye kapak (tasarımdaki örnek kapak): sızıntı rengi bundan çıkar.
    internal static BitmapSource SampleCover()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0xF5, 0x9E, 0x0B), Color.FromRgb(0xDB, 0x27, 0x77), 45), null, new Rect(0, 0, 28, 28));
        }

        var rtb = new RenderTargetBitmap(28, 28, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }
}
