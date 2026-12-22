using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Koy.App.Features.Menu;
using Koy.App.Features.Settings;
using Koy.App.Features.Wizard;
using Koy.App.Resources;
using Koy.Core.Dock;
using Koy.Core.Settings;

namespace Koy.UiSnapshots;

/// <summary>
/// Koy'un pencerelerini ekrana çıkarmadan PNG'ye çevirir. Hiçbir Win32 kancası, AppBar ya da görev çubuğu
/// servisi başlatılmaz; pencereler gösterilmez, yalnız ölçülüp çizilir.
/// Kullanım: Koy.UiSnapshots --out &lt;klasör&gt; --prefix once|sonra [--theme dark|light|both] [--scene all|uninstall|centik|muzik-sarma|muzik-renk|muzik-kaynak|muzik-akis|muzik-duraklat|centik-erisim|geri-al|ekran-karti|dock|dockbar|jumplist|startmenu|eklentiler|efektler]
/// <c>--scene jumplist</c>: dock sağ tık menüsünün bölümlü atlama listesi hâli (sentetik veri).
/// <c>--scene startmenu</c>: Başlat düğmesinin sağ tık menüsü (Win+X karşılığı), alt menü açık hâliyle.
/// <c>--scene eklentiler</c>: Eklentiler sayfası (depodaki store/ klasöründen sahte ağla; kurulum, uygulama ve hata durumları).
/// <c>--scene koy-grafit</c>: 0.3 Koy penceresi (bayrak açık) ve bayrak kapatılınca geri gelen bugünkü sayfalar; <c>koy-grafit-olcum</c> / <c>koy-klasik-olcum</c> hareket ve bellek ölçümü.
/// <c>--scene uninstall</c>: yalnız Hakkında sayfası ve kaldırma onay görünümü (kaldırıcı hiçbir zaman çalıştırılmaz).
/// <c>--scene efekt-video</c>: video arka planlı çentiğin 4 sn'lik döngüsü kare kare (&lt;out&gt;/&lt;önayar&gt;/f000.png). <c>--preset a,b</c> süzer, <c>--fps</c> (vars. 15).
/// <c>--scene sitedock</c>: tanıtım sitesi için, görev çubuğuna sabitlenmiş gerçek uygulamalarla kapsül dock.
/// <c>--scene dock-kip-degisimi</c>: ekranda gerçek DockWindow; kapsül ↔ tam genişlik geçişinde Win32 penceresi ile WPF düzenini karşılaştırır.
/// <c>--user-theme &lt;yol&gt;</c>: o user-theme.json dosyasını (ör. store/ tema paketinin theme.json'ı) uygulayarak çizer; %AppData% dosyasına dokunulmaz.
/// <c>--lang en|tr</c>: arayüz dili (çentik sahneleri; verilmezse makinenin dili). İngilizce README ve site görüntüleri için.
/// <c>--transparent</c>: gri zemin çizilmez (siteye doğrudan konacak görüntüler). <c>--scale 2</c>: çözünürlük çarpanı (varsayılan 1,5).
/// </summary>
public static partial class Program
{
    private static double Scale = 1.5;

    /// <summary>Gri zemin yerine saydam zemin.</summary>
    private static bool Transparent;

    private static readonly string[] PageNames =
        ["genel", "centik", "dock", "ekranlar", "gorunum", "kisayollar", "dikte", "performans", "hakkinda", "gelismis"];

    /// <summary>Görüntülerde kullanılan malzeme (Katı / Buzlu / Cam).</summary>
    internal static Koy.Core.Appearance.MaterialLevel Material { get; private set; } = Koy.Core.Appearance.MaterialLevel.Solid;

    /// <summary>--settings ile verilen ayar dosyası (gerçek yükleme ve göç yolundan geçer; çentik sahneleri bunu kullanır). Dosya değiştirilmez: bir kopya verilmelidir.</summary>
    internal static string? SettingsPath { get; private set; }

    /// <summary>--user-theme ile verilen stil dosyası; null ise kullanıcı stili uygulanmaz (temasız görünüm).</summary>
    internal static string? UserThemePath { get; private set; }

    /// <summary>Çizimin arkasındaki zemin; saydam yüzeyler bunu gösterir.</summary>
    private static Color Backdrop = Color.FromRgb(0x7A, 0x80, 0x8C);

    /// <summary>--lang ile verilen arayüz dili ("en" / "tr"); null ise ayarın varsayılanı.</summary>
    private static string? Language;
    // --sample-threads: hareket ölçümünde sıcak iş parçacıklarının yığınlarını da örnekle (teşhis).
    private static bool SampleThreads;

    [STAThread]
    public static int Main(string[] args)
    {
        var outDir = Arg(args, "--out") ?? Path.Combine(Environment.CurrentDirectory, "ui-snapshots");
        var prefix = Arg(args, "--prefix") ?? "snap";
        var themeArg = (Arg(args, "--theme") ?? "dark").ToLowerInvariant();
        var scene = (Arg(args, "--scene") ?? "all").ToLowerInvariant();
        Transparent = args.Contains("--transparent");
        SampleThreads = args.Contains("--sample-threads");
        if (Arg(args, "--lang") is "en" or "tr")
        {
            Language = Arg(args, "--lang");
            var culture = new System.Globalization.CultureInfo(Language == "en" ? "en-US" : "tr-TR");
            System.Globalization.CultureInfo.CurrentUICulture = culture;
            System.Globalization.CultureInfo.CurrentCulture = culture;
            System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
        }
        if (Arg(args, "--settings") is { Length: > 0 } settingsPath)
            SettingsPath = Path.GetFullPath(settingsPath);
        if (Arg(args, "--user-theme") is { Length: > 0 } userTheme)
        {
            UserThemePath = Path.GetFullPath(userTheme);
            Koy.App.Resources.ThemeManager.UserStylePath = UserThemePath;
        }
        if (double.TryParse(Arg(args, "--scale"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var scale) && scale is >= 1 and <= 4)
            Scale = scale;
        // Malzeme (kati | buzlu | cam) ve saydam yüzeyin arkasındaki duvar kağıdı (light | dark; verilmezse orta gri).
        // Duvar kağıdı hiçbir zaman gerçek masaüstünden okunmaz; verilen renk okunabilirlik korumasına da girer.
        Material = Arg(args, "--material") switch
        {
            "buzlu" or "frosted" => Koy.Core.Appearance.MaterialLevel.Frosted,
            "cam" or "glass" => Koy.Core.Appearance.MaterialLevel.Glass,
            _ => Koy.Core.Appearance.MaterialLevel.Solid
        };
        Koy.Core.Appearance.Rgb? wallpaper = (Arg(args, "--wallpaper") ?? "").ToLowerInvariant() switch
        {
            "light" => new Koy.Core.Appearance.Rgb(236, 240, 246),
            "dark" => new Koy.Core.Appearance.Rgb(24, 30, 44),
            _ => null
        };
        if (wallpaper is { } w)
            Backdrop = Color.FromRgb(w.R, w.G, w.B);
        MaterialState.SetWallpaperForPreview(wallpaper);
        Directory.CreateDirectory(outDir);

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SnapshotTheme.Install(app);

        var themes = themeArg == "both" ? new[] { "dark", "light" } : new[] { themeArg };
        foreach (var theme in themes)
        {
            SnapshotTheme.Apply(app, theme);
            if (scene == "uninstall")
                RenderUninstall(outDir, prefix, theme);
            else if (scene == "centik")
                RenderCentik(outDir, prefix, theme);
            else if (scene == "grafit")
                RenderGraphite(outDir, prefix, theme);
            else if (scene == "muzik-duraklat")
                MeasureMusicFlow(Path.Combine(outDir, $"{prefix}-{theme}-muzik-duraklat.json"), checkPause: true);
            else if (scene == "muzik-akis")
                MeasureMusicFlow(Path.Combine(outDir, $"{prefix}-{theme}-muzik-akis.json"));
            else if (scene == "muzik-renk")
                RenderMusicColors(n => Path.Combine(outDir, $"{prefix}-{theme}-muzik-renk-{n}.png"));
            else if (scene == "muzik-kaynak")
                MeasureMusicResources(Path.Combine(outDir, $"{prefix}-{theme}-muzik-kaynak.json"));
            else if (scene == "muzik-sarma")
                RenderScrubScenes(n => Path.Combine(outDir, $"{prefix}-{theme}-{n}.png"));
            else if (scene is "ekran-karti" or "screenshot-card")
                RenderScreenshotCardScenes(n => Path.Combine(outDir, $"{prefix}-{theme}-{n}.png"));
            else if (scene == "geri-al")
                RenderUndoStripScenes(n => Path.Combine(outDir, $"{prefix}-{theme}-{n}.png"));
            else if (scene == "centik-erisim")
                RenderNotchAccessibilityScenes(n => Path.Combine(outDir, $"{prefix}-{theme}-{n}.png"));
            else if (scene is "efektler" or "effects")
                RenderEffects(outDir, prefix, theme);
            else if (scene == "efekt-video")
                RenderEffectVideos(outDir, Arg(args, "--preset"), int.TryParse(Arg(args, "--fps"), out var fps) && fps is >= 1 and <= 30 ? fps : 15);
            else if (scene == "efekt-cpu")
                MeasureEffects();
            else if (scene is "grafit-olcum" or "yapisik-olcum" or "klasik-olcum")
                MeasureNotchMotion(outDir, scene == "grafit-olcum" ? Koy.Core.Notch.NotchStyleMode.Floating : Koy.Core.Notch.NotchStyleMode.Pinned);
            else if (scene is "dock-grafit" or "dockgraphite")
                DockGraphiteSnapshots.Render(outDir, prefix, theme, RenderElement);
            else if (scene == "dock-grafit-olcum")
                DockMotionMeasure.Run(outDir);
            else if (scene == "muzik-kayit")
                MusicPromoRecorder.Record(outDir, prefix + "-" + theme, MakeMusicNotchForRecording);
            else if (scene == "sozler-canli")
            {
                LyricsLiveCheck.Run(outDir, prefix + "-" + theme, RenderElement);
                LyricsInNotchCheck(outDir, prefix + "-" + theme);
            }
            else if (scene == "arama")
                SearchSnapshots.Render(outDir, prefix, theme, RenderElement);
            else if (scene == "dock-kip-degisimi")
                DockSwitchMeasure.Run(outDir);
            else if (scene == "sitedock")
                DockBarSnapshots.RenderSite(outDir, prefix, theme, RenderElement);
            else if (scene is "dockbar" or "dockbars")
                DockBarSnapshots.Render(outDir, prefix, theme, RenderElement);
            else if (scene is "pil" or "battery")
                RenderBattery(outDir, prefix, theme);
            else if (scene is "dock-surukle" or "dockdrag")
                DockBarSnapshots.RenderDrag(outDir, prefix, theme, RenderElement);
            else if (scene is "kontrol" or "control")
                RenderControl(outDir, prefix, theme);
            else if (scene is "ana" or "home")
                RenderHome(outDir, prefix, theme);
            else if (scene is "ayar" or "settings")
                RenderSettingsPages(outDir, prefix, theme);
            else if (scene is "koy-grafit" or "koygraphite")
                KoyGraphiteSnapshots.Render(outDir, prefix, theme, Material, RenderElement);
            else if (scene == "koy-grafit-olcum")
                KoyGraphiteSnapshots.Measure(outDir);
            else if (scene is "klasor-tam" or "folder-fullwidth")
                DockBarSnapshots.RenderFolderFullWidth(outDir, prefix, theme, RenderElement);
            else if (scene is "taskbar" or "gorevcubugu")
                DockBarSnapshots.RenderTaskbar(outDir, prefix, theme, RenderElement);
            else if (scene is "dock-sistem" or "docksystem")
                DockBarSnapshots.RenderSystemArea(outDir, prefix, theme, RenderElement);
            else if (scene is "dockmat" or "dockmaterial")
                DockBarSnapshots.RenderMaterials(outDir, prefix, theme, RenderElement);
            else if (scene is "dock" or "folder" or "folders")
                RenderDockFolders(outDir, prefix, theme);
            else if (scene is "jumplist" or "atlama")
                JumpListSnapshots.Render(outDir, prefix, theme, RenderElement);
            else if (scene is "startmenu" or "baslat")
                StartMenuSnapshots.Render(outDir, prefix, theme, RenderElement);
            else if (scene is "eklentiler" or "extensions")
                ExtensionSnapshots.Render(outDir, prefix, theme, RenderElement);
            else
            {
                RenderAll(outDir, prefix, theme);
                RenderDockFolders(outDir, prefix, theme);
                JumpListSnapshots.Render(outDir, prefix, theme, RenderElement);
                StartMenuSnapshots.Render(outDir, prefix, theme, RenderElement);
                ExtensionSnapshots.Render(outDir, prefix, theme, RenderElement);
            }
        }

        Console.WriteLine($"Bitti: {outDir}");
        // Ölçüm sahneleri (dock-kip-degisimi) uyumsuzlukta Environment.ExitCode = 1 bırakır.
        return Environment.ExitCode;
    }

    // Kayıt sahnesi için: örnek medya dışarıdan yönetilir (parça değişimi), konum gerçek zamanla ilerler.
    private static (Koy.App.Features.Notch.NotchWindow Window, Koy.App.Features.Notch.NotchViewModel Vm, FakeMedia Media, byte[] SecondCover) MakeMusicNotchForRecording()
    {
        var info = new Koy.Core.Media.MediaInfo(Sample.T("Gece Yolculuğu", "Night Drive"), Sample.T("Mor ve Ötesi", "The Coves"), "Spotify.exe", true, FakeCover(300, 300));
        var media = new FakeMedia(info, liveClock: true);
        // Şarjda: pilde "hareketi azalt" ses çubuklarını kapatırdı, ayna dalga kayda girmezdi.
        var set = MakeNotch(music: true, liveClock: true, media: media, power: new FakePower(86, charging: true));
        return (set.Window, set.Vm, media, FakeCover(300, 300, warm: true));
    }

    // Sözler gerçek müzik sayfasının içinde (#182): çentik penceresi ekran dışında gösterilir, Müzik sayfası açık,
    // konum gerçek zamanla ilerler. Etkin satır, kayma ve satır saydamlıkları yarım saniyede bir yazılır.
    private static void LyricsInNotchCheck(string outDir, string prefix)
    {
        var set = MakeNotch(music: true, liveClock: true);
        set.Window.Left = -4000;
        set.Window.Top = -4000;
        set.Window.Show();
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        set.Vm.ShowHomePageCommand.Execute(Koy.Core.Notch.NotchHomePage.Music);
        set.Vm.Music.Lyrics.SetAllowed(true);
        var log = new List<string>();
        var start = DateTime.Now;
        while ((DateTime.Now - start).TotalSeconds < 8)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);

            var view = FindDescendant<Koy.App.Features.Music.LyricsView>((DependencyObject)set.Window.Content);
            var host = view?.FindName("LinesHost") as System.Windows.Controls.ItemsControl;
            var ops = new List<string>();
            for (var i = 0; host is not null && i < host.Items.Count; i++)
                if (host.ItemContainerGenerator.ContainerFromIndex(i) is UIElement c)
                    ops.Add(c.Opacity.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            var lyrics = set.Vm.Music.Lyrics;
            log.Add(FormattableString.Invariant($"{(DateTime.Now - start).TotalSeconds:0.0}s durum={lyrics.State} gosterilen={lyrics.IsShown} etkin={lyrics.ActiveLine?.Text ?? "-"} gorunur={view?.IsVisible} gorunumSaydam={view?.Opacity:0.00} boy={view?.ActualHeight:0} kayma={(host?.RenderTransform as System.Windows.Media.TranslateTransform)?.Y:0.0} satir=[{string.Join(" ", ops)}]"));
        }
        File.WriteAllLines(Path.Combine(outDir, prefix + "-sozler-centikte.txt"), log);
        foreach (var line in log)
            Console.WriteLine(line);
        set.Window.Close();
        set.Vm.Dispose();
    }

    private static void RenderDockFolders(string outDir, string prefix, string theme)
    {
        DockFolderSnapshots.Render(outDir, prefix, theme, RenderElement);
    }

    private static void RenderAll(string outDir, string prefix, string theme)
    {
        // Ayarlar geçici bir dosyada: gerçek %AppData%\Koy\settings.json'a dokunulmaz.
        var tempSettings = Path.Combine(Path.GetTempPath(), "koy-uisnap-" + Guid.NewGuid().ToString("N") + ".json");
        var store = new SettingsStore(tempSettings);
        store.Save(new AppSettings { General = new GeneralSettings { FirstRunCompleted = true }, Appearance = new AppearanceSettings { Material = Material } });

        try
        {
            var vm = new KoyWindowViewModel(store);
            var win = new KoyWindow(vm);
            // Sayfanın tamamı görünsün diye kaydırma kapatılır, pencere içeriğe göre uzar.
            if (win.FindName("ContentScrollViewer") is System.Windows.Controls.ScrollViewer sv)
                sv.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;

            // İlk ölçüm sayfa şablonlarını kurar; ardından her sayfa gerçek boyutuyla çizilir.
            ((FrameworkElement)win.Content).Measure(new Size(880, double.PositiveInfinity));
            for (var i = 0; i < PageNames.Length; i++)
            {
                vm.SelectPage(i);
                RenderElement((FrameworkElement)win.Content, 880, 680, Path.Combine(outDir, $"{prefix}-{theme}-koy-{PageNames[i]}.png"));
            }

            // "Yalnız değişenleri göster" filtre görünümü: değişmeyen sayfada boş durum, değişen sayfada gruplu satırlar
            vm.SelectPage(0);
            vm.ShowChangedOnly = true;
            RenderElement((FrameworkElement)win.Content, 880, 680, Path.Combine(outDir, $"{prefix}-{theme}-koy-genel-yalniz-degisenler.png"));

            vm.MusicLyricsEnabled = true;
            vm.NotchOpenBehavior = Koy.Core.Notch.NotchOpenBehavior.Click;
            vm.SelectPage(1);
            RenderElement((FrameworkElement)win.Content, 880, 680, Path.Combine(outDir, $"{prefix}-{theme}-koy-centik-yalniz-degisenler.png"));
            vm.ShowChangedOnly = false;

            var wizardVm = new SetupWizardViewModel(store);
            var wizard = new SetupWizardWindow(wizardVm);
            for (var step = 1; step <= SetupWizardViewModel.LastStep; step++)
            {
                wizardVm.CurrentStep = step;
                RenderElement((FrameworkElement)wizard.Content, 880, 600, Path.Combine(outDir, $"{prefix}-{theme}-sihirbaz-{step}.png"));
            }

            // Güncelleme ve Neler Geldi görünümleri
            vm.HasAvailableUpdate = true;
            vm.AvailableVersionText = string.Format(System.Globalization.CultureInfo.CurrentCulture, Koy.App.Resources.Strings.Get("UpdateAvailableBadge"), "0.2.0");
            RenderElement((FrameworkElement)win.Content, 880, 680, Path.Combine(outDir, $"{prefix}-{theme}-koy-guncelleme-dugme.png"));
            vm.SelectPage(Array.IndexOf(PageNames, "hakkinda"));
            RenderElement((FrameworkElement)win.Content, 880, 680, Path.Combine(outDir, $"{prefix}-{theme}-koy-hakkinda-guncelleme.png"));
            vm.SelectPage(1);

            // Gerçek UpdateInfo yok (OpenUpdateOverlay yeni sürüm bilinmeyince açılmaz): pencere metinleri elle kurulur.
            vm.UpdateModalTitleText = Koy.App.Resources.Strings.Get("UpdateModalTitle");
            vm.UpdateModalIntroText = string.Format(System.Globalization.CultureInfo.CurrentCulture, Koy.App.Resources.Strings.Get("UpdateModalIntro"), "0.2.0");
            vm.IsUpdateOverlayOpen = true;
            vm.UpdateHighlights.Clear();
            vm.UpdateHighlights.Add("Windows 11 24H2 için yeni sistem tepsisi kancası");
            vm.UpdateHighlights.Add("Hızlı başlat için klavye gezintisi ve odak halkası");
            RenderElement((FrameworkElement)win.Content, 880, 680, Path.Combine(outDir, $"{prefix}-{theme}-koy-guncelleme-onay.png"));

            vm.IsDownloadingUpdate = true;
            vm.DownloadProgress = 64;
            RenderElement((FrameworkElement)win.Content, 880, 680, Path.Combine(outDir, $"{prefix}-{theme}-koy-guncelleme-indiriliyor.png"));

            vm.IsDownloadingUpdate = false;
            vm.UpdateErrorText = Koy.App.Resources.Strings.Get("UpdateDownloadFailed");
            RenderElement((FrameworkElement)win.Content, 880, 680, Path.Combine(outDir, $"{prefix}-{theme}-koy-guncelleme-hata.png"));
            vm.UpdateErrorText = "";
            vm.CloseUpdateOverlay();

            vm.OpenWhatsNewOverlay();
            if (vm.WhatsNewHighlights.Count == 0)
            {
                vm.WhatsNewHighlights.Add("Yeni çentik tasarımı ve yay fiziği");
                vm.WhatsNewHighlights.Add("Pano geçmişi ve sabitlenenler sekmesi");
            }
            RenderElement((FrameworkElement)win.Content, 880, 680, Path.Combine(outDir, $"{prefix}-{theme}-koy-neler-geldi.png"));
            // Alt kategoriler (Eklenenler, Düzeltmeler) kaydırınca görünür: notların sonu da çizilir.
            if (win.FindName("WhatsNewCard") is DependencyObject whatsNewCard)
            {
                foreach (var notesScroll in FindAll<System.Windows.Controls.ScrollViewer>(whatsNewCard))
                    notesScroll.ScrollToEnd();
                RenderElement((FrameworkElement)win.Content, 880, 680, Path.Combine(outDir, $"{prefix}-{theme}-koy-neler-geldi-alt.png"));
            }
            vm.CloseWhatsNewOverlay();

            var menu = new SagAltMenuWindow(new SagAltMenuViewModel(store));
            RenderElement((FrameworkElement)menu.Content, 320, 0, Path.Combine(outDir, $"{prefix}-{theme}-sagalt-menu.png"));

            var menuWithUpdate = new SagAltMenuWindow(new SagAltMenuViewModel(store) { HasAvailableUpdate = true, AvailableVersionText = "Yeni sürüm: 0.2.0" });
            RenderElement((FrameworkElement)menuWithUpdate.Content, 320, 0, Path.Combine(outDir, $"{prefix}-{theme}-sagalt-menu-guncelleme.png"));
        }
        finally
        {
            try { File.Delete(tempSettings); } catch { }
        }
    }

    /// <summary>
    /// Çentik H arayüzü (Ana, Odak, Raf, Kontrol ve kapalı çentik) ve ayarlardaki hava durumu bölümü.
    /// Çentik gerçek NotchWindow ve NotchViewModel ile kurulur ama gösterilmez; medya, pil, hava, ses ve radyo
    /// servisleri sahte (CentikFakes.cs), zamanlayıcılar gerçek. Gerçek veriye ve görev çubuğuna dokunulmaz.
    /// </summary>
    private static void RenderCentik(string outDir, string prefix, string theme)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "koy-uisnap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var store = new SettingsStore(Path.Combine(tempDir, "settings.json"));
        store.Save(new AppSettings { General = new GeneralSettings { FirstRunCompleted = true }, Appearance = new AppearanceSettings { Material = Material } });

        try
        {
            string Name(string n) => Path.Combine(outDir, $"{prefix}-{theme}-{n}.png");
            RenderNotchScenes(Name);
            // Ayarlar › Çentik › Hava durumu (örnek arama sonuçlarıyla)
            var kvm = new KoyWindowViewModel(store);
            var win = new KoyWindow(kvm);
            if (win.FindName("ContentScrollViewer") is System.Windows.Controls.ScrollViewer sv)
                sv.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
            var root = (FrameworkElement)win.Content;
            root.Measure(new Size(880, double.PositiveInfinity));
            kvm.SelectPage(1);
            RenderElement(root, 880, 680, Name("ayar-centik-hava-bos"));

            kvm.Weather.Query = "Ankara";
            kvm.Weather.Results.Add(new Koy.Core.Weather.GeoPlace("Ankara", "Ankara", "Türkiye", 39.92, 32.85));
            kvm.Weather.Results.Add(new Koy.Core.Weather.GeoPlace("Ankara", null, "Gabon", -1.5, 10.5));
            RenderElement(root, 880, 680, Name("ayar-centik-hava-sonuc"));

            kvm.Weather.SelectPlaceCommand.Execute(kvm.Weather.Results[0]);
            RenderElement(root, 880, 680, Name("ayar-centik-hava-secili"));

            kvm.SelectPage(8);
            RenderElement(root, 880, 680, Name("ayar-hakkinda-atif"));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    /// <summary>
    /// 0.3 Grafit Ada çentiği (<c>--scene grafit</c>): aynı durumlar ekrana yapışık (<c>yapisik-*</c>, varsayılan) ve yüzen
    /// ada (<c>yuzen-*</c>) biçiminde çizilir. Sonda Windows 10 düz görünümü (<c>grafit-win10-*</c>) ve Koy › Çentik › Davranış
    /// sayfasındaki Biçim satırı.
    /// </summary>
    private static void RenderGraphite(string outDir, string prefix, string theme)
    {
        string Name(string n) => Path.Combine(outDir, $"{prefix}-{theme}-{n}.png");
        foreach (var (style, look) in new[] { (Koy.Core.Notch.NotchStyleMode.Pinned, "yapisik"), (Koy.Core.Notch.NotchStyleMode.Floating, "yuzen") })
            RenderGraphiteStates(style, n => Name($"{look}-{n}"));

        var realBuild = Koy.App.Features.Notch.NotchGraphiteResources.OsBuild;
        try
        {
            Koy.App.Features.Notch.NotchGraphiteResources.OsBuild = 19045;
            var flat = MakeNotch(music: true);
            flat.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
            flat.Vm.ShowHomePageCommand.Execute(Koy.Core.Notch.NotchHomePage.Music);
            Flush();
            ShotNotch(flat, Name("grafit-win10-muzik"), expanded: true);
            flat.Vm.ShowHomePageCommand.Execute(Koy.Core.Notch.NotchHomePage.Home);
            Flush();
            ShotNotch(flat, Name("grafit-win10-ana"), expanded: true);
            flat.Vm.Dispose();
        }
        finally
        {
            Koy.App.Features.Notch.NotchGraphiteResources.OsBuild = realBuild;
        }

        var tempDir = Path.Combine(Path.GetTempPath(), "koy-uisnap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var store = new SettingsStore(Path.Combine(tempDir, "settings.json"));
            store.Save(new AppSettings { General = new GeneralSettings { FirstRunCompleted = true }, Appearance = new AppearanceSettings { Material = Material } });
            var kvm = new KoyWindowViewModel(store);
            var win = new KoyWindow(kvm);
            if (win.FindName("ContentScrollViewer") is System.Windows.Controls.ScrollViewer sv)
                sv.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
            ((FrameworkElement)win.Content).Measure(new Size(880, double.PositiveInfinity));
            for (var sub = 0; sub < 4; sub++)
            {
                ShowSettingsTopic(win, 1, sub);
                RenderElement((FrameworkElement)win.Content, 880, 1500, Name($"ayar-centik-{sub}"));
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static void RenderGraphiteStates(Koy.Core.Notch.NotchStyleMode style, Func<string, string> name)
    {
        var set = MakeNotch(music: false, notchStyle: style);
        ShotNotch(set, name("kapali"), expanded: false);
        set.Vm.ShowVolume(0.62f, false);
        Flush();
        ShotNotch(set, name("ses"), expanded: false);
        set.Vm.Dispose();

        set = MakeNotch(music: false, notchStyle: style);
        set.Vm.Osd.ShowCard(new Koy.Core.Notch.NotchCard(Koy.Core.Notch.NotchCardKind.Notification,
            Sample.T("Sunumu gönder", "Send the slides"), Sample.T("Hatırlatma · 14:30", "Reminder · 2:30 PM"),
            AppName: "Koy"), TimeSpan.FromMinutes(5));
        Flush();
        ShotNotch(set, name("kart"), expanded: false);
        set.Vm.Dispose();

        set = MakeNotch(music: true, notchStyle: style);
        ShotNotch(set, name("kapali-muzik"), expanded: false);
        // İki etkinlik: müzik çalarken odak zamanlayıcısı başlar.
        set.Timers.Toggle(Koy.Core.Timers.FocusKind.Focus);
        Flush();
        ShotNotch(set, name("iki-etkinlik"), expanded: false);
        set.Timers.Toggle(Koy.Core.Timers.FocusKind.Focus);

        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        set.Vm.Music.SetSpectrumAllowed(true);
        set.Vm.Music.Spectrum.Push([0.3f, 0.55f, 0.8f, 0.45f, 0.9f, 0.7f, 0.35f, 0.6f, 0.85f, 1f, 0.5f, 0.3f, 0.45f, 0.75f, 0.9f, 0.6f, 0.35f, 0.7f, 0.85f, 0.45f, 0.3f, 0.5f, 0.7f, 0.35f]);
        set.Vm.ShowHomePageCommand.Execute(Koy.Core.Notch.NotchHomePage.Music);
        Flush();
        ShotNotch(set, name("muzik"), expanded: true);
        set.Vm.ShowHomePageCommand.Execute(Koy.Core.Notch.NotchHomePage.Home);
        Flush();
        ShotNotch(set, name("ana"), expanded: true);
        foreach (var (panel, label) in new[]
                 {
                     (Koy.Core.Notch.NotchPanel.Focus, "odak"), (Koy.Core.Notch.NotchPanel.Calendar, "takvim"),
                     (Koy.Core.Notch.NotchPanel.ControlCenter, "kontrol"), (Koy.Core.Notch.NotchPanel.System, "sistem"),
                 })
        {
            set.Vm.Controller.GoToPanel(panel);
            Flush();
            ShotNotch(set, name(label), expanded: true);
        }

        set.Vm.Dispose();
    }

    /// <summary>Arka plan iş parçacıklarının Dispatcher.Invoke'ları işlensin diye verilen süre boyunca kuyruğu pompalar.</summary>
    private static void PumpFor(TimeSpan duration)
    {
        var until = DateTime.UtcNow + duration;
        do
        {
            Flush();
            Thread.Sleep(5);
        }
        while (DateTime.UtcNow < until);
    }

    private static void Flush() =>
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);

    private sealed record NotchSet(
        Koy.App.Features.Notch.NotchWindow Window,
        Koy.App.Features.Notch.NotchViewModel Vm,
        Koy.Core.Timers.FocusTimers Timers);

    private static NotchSet MakeNotch(bool music, IReadOnlyList<Koy.Core.Shelf.ShelfItem>? shelf = null, List<string>? tileOrder = null,
        bool locationBlocked = false, bool audioConnected = true, bool bluetoothNoneConnected = false, Func<Koy.Core.SystemStats.ISystemStatsService>? statsFactory = null,
        bool brightnessSupported = true, bool wideCover = false, Koy.Core.Notch.NotchStyleMode notchStyle = Koy.Core.Notch.NotchStyleMode.Pinned,
        Koy.Core.Notch.IdleDisplayMode idleMode = Koy.Core.Notch.IdleDisplayMode.ClockAndBattery, FakePower? power = null, string? language = null,
        bool clockShowDate = false, string? liveBackground = null, bool liveClock = false, FakeMedia? media = null,
        Koy.Core.Notch.HomeCard[]? homeCards = null, Koy.Core.Power.KeepAwakeController? keepAwake = null)
    {
        var settings = new AppSettings
        {
            General = new GeneralSettings
            {
                FirstRunCompleted = true
            },
            Notch = new NotchSettings
            {
                Style = notchStyle,
                IdleDisplay = idleMode,
                ClockShowDate = clockShowDate,
                ControlCenterLayout = tileOrder is null ? new AppSettings().Notch.ControlCenterLayout : new Koy.Core.Settings.ValueList<string>(tileOrder),
                LiveBackgroundTarget = liveBackground is null ? Koy.Core.Notch.LiveBackgroundTarget.None : Koy.Core.Notch.LiveBackgroundTarget.Notch,
                LiveBackgroundPreset = liveBackground ?? Koy.Core.Notch.LiveBackgroundPresets.DefaultId,
                HomeCards = homeCards is null ? new AppSettings().Notch.HomeCards : new Koy.Core.Settings.ValueList<Koy.Core.Notch.HomeCard>(homeCards)
            },
            Appearance = new AppearanceSettings
            {
                Material = Material
            },
            Weather = new WeatherSettings
            {
                LocationSource = Koy.Core.Weather.WeatherLocationSource.City,
                City = Sample.T("İstanbul, Türkiye", "Istanbul, Turkey"),
                Latitude = 41.01,
                Longitude = 28.97
            }
        };
        // --settings: ayarlar gerçek SettingsStore yükleme ve göç yolundan gelir (kullanıcının dosyasının kopyası).
        if (SettingsPath is not null)
            settings = new SettingsStore(SettingsPath).Load();
        if ((language ?? Language) is { } lang)
            settings.General.Language = lang;

        var controller = new Koy.Core.Notch.NotchController();
        controller.SetEnabledPanels(Koy.Core.Notch.NotchPanels.Order);
        var timers = new Koy.Core.Timers.FocusTimers(Koy.Core.Timers.PomodoroConfig.Default);
        var info = music ? new Koy.Core.Media.MediaInfo(Sample.T("Gece Yolculuğu", "Night Drive"), Sample.T("Mor ve Ötesi", "The Coves"), "Spotify.exe", true, wideCover ? FakeCover(150, 83) : FakeCover(300, 300)) : null;

        var vm = new Koy.App.Features.Notch.NotchViewModel(
            settings,
            controller,
            // Yakalama başlatılmayan servis: çubuklar aşağıda sahte düzeylerle doldurulur, gerçek ses okunmaz.
            new Koy.App.Features.Music.MusicViewModel(media ?? new FakeMedia(info, liveClock), spectrumAcquire: () => new Koy.Platform.Audio.SpectrumCaptureService(), lyricsProvider: new FakeLyrics()),
            new Koy.App.Features.ControlCenter.ControlCenterViewModel(
                () => new FakeAudio(), () => new FakeRadio(), null, () => new FakeBrightness(brightnessSupported), new FakeFocusAssist(), settings,
                wifiFactory: () => new FakeWifi(locationBlocked),
                bluetoothDevices: new Koy.App.Features.ControlCenter.BluetoothDevicesViewModel(() => new FakeBluetooth(audioConnected, !bluetoothNoneConnected), null),
                keepAwake: keepAwake ?? new Koy.Core.Power.KeepAwakeController(new FakeExecutionState())),
            new Koy.App.Features.Status.StatusViewModel(power ?? new FakePower(), new FakeWeather(), settings),
            new Koy.App.Features.Focus.FocusViewModel(timers, settings, tasks: MakeTasks()),
            new Koy.App.Features.Shelf.ShelfViewModel(new FakeShelf(shelf ?? [])),
            MakeCalendar(settings),
            new Koy.App.Features.SystemInfo.SystemStatsViewModel(statsFactory ?? (() => new FakeSystemStats()), () => { }, cleaner: new FakeMemoryCleaner()),
            MakeQuickLaunch(),
            new Koy.App.Features.ClipboardPanel.ClipboardViewModel(new FakeClipboard()));

        var window = new Koy.App.Features.Notch.NotchWindow { DataContext = vm };
        return new NotchSet(window, vm, timers);
    }

    // Deneme kapağı: 300 px desenli PNG (gerçek kapaklar 300–640 px); keskinlik ve yuvarlak köşe kontrolü için ince çizgiler.
    private static byte[] FakeCover(int width, int height, bool warm = false)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                var line = x % 20 == 0 || y % 20 == 0;
                pixels[i] = (byte)(line ? 255 : warm ? 40 : 80 + x / 3);
                pixels[i + 1] = (byte)(line ? 255 : warm ? 90 + y / 3 : 40 + y / 3);
                pixels[i + 2] = (byte)(line ? 255 : warm ? 160 + x / 4 : 140);
                pixels[i + 3] = 255;
            }
        var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, width * 4);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    // Tek kullanımlık geçici dosyalar: gerçek tasks.json / events.json'a dokunulmaz.
    private static string TempFile(string name) => Path.Combine(Path.GetTempPath(), "koy-uisnap-h-" + Guid.NewGuid().ToString("N") + "-" + name);

    private static Koy.App.Features.Focus.TasksViewModel MakeTasks()
    {
        var service = new Koy.Core.Tasks.TaskService(TempFile("tasks.json"));
        var done = service.Add(Sample.T("Sunumu gönder", "Send the slides"));
        service.Add(Sample.T("Raporu gözden geçir", "Review the report"));
        service.Add(Sample.T("Toplantı notlarını yaz", "Write meeting notes"), new TimeOnly(16, 0));
        service.Add(Sample.T("Spor", "Workout"), new TimeOnly(18, 30));
        service.SetDone(done!.Id, true);
        return new Koy.App.Features.Focus.TasksViewModel(service);
    }

    private static Koy.App.Features.Calendar.CalendarViewModel MakeCalendar(AppSettings settings)
    {
        // Önbellek de geçici dosyada: yoksa kullanıcının gerçek Google/Outlook etkinlikleri görüntüye karışır.
        var events = new Koy.App.Features.Calendar.SharedEvents(
            new Koy.Core.Calendar.EventStore(TempFile("events.json")),
            new Koy.Core.Calendar.CalendarCacheStore(TempFile("calendar-cache.json")));
        var today = DateOnly.FromDateTime(DateTime.Today);
        events.Book.Add(Sample.T("Takım toplantısı", "Team meeting"), today, new TimeOnly(14, 0));
        events.Book.Add(Sample.T("Diş randevusu", "Dentist"), today, new TimeOnly(17, 30));
        events.Book.Add(Sample.T("Sunum", "Presentation"), today.AddDays(2), new TimeOnly(10, 0));
        events.Book.Add(Sample.T("Doğum günü", "Birthday"), today.AddDays(5), new TimeOnly(19, 0));
        events.Book.Add(Sample.T("Fatura son gün", "Bill due"), today.AddDays(-3), new TimeOnly(12, 0));
        return new Koy.App.Features.Calendar.CalendarViewModel(settings, events);
    }

    private static Koy.App.Features.Home.QuickLaunchViewModel MakeQuickLaunch()
    {
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var service = new Koy.Core.QuickLaunch.QuickLaunchService(
            [Path.Combine(win, "notepad.exe"), Path.Combine(win, "System32", "calc.exe"), Path.Combine(win, "System32", "mspaint.exe"),
             Path.Combine(win, "explorer.exe"), Path.Combine(win, "System32", "cmd.exe")],
            _ => { }, new FakeShellActions());
        return new Koy.App.Features.Home.QuickLaunchViewModel(service);
    }

    // Simgeler arka planda çözülür: kısa süre bekleyip iş parçacığı kuyruğunu boşalt.
    private static void Settle()
    {
        for (var i = 0; i < 8; i++)
        {
            Thread.Sleep(120);
            Flush();
        }
    }

    private static void ShotNotch(NotchSet set, string path, bool expanded)
    {
        var shape = (Koy.App.Features.Notch.NotchShape)set.Window.FindName("Notch");
        // Boyut ve köşe görünüm modelinin hedefinden, hareket yerleşmiş.
        _ = expanded;
        set.Window.SettleForSnapshot();
        shape.Width = set.Vm.TargetWidth;
        shape.Height = set.Vm.TargetHeight;
        shape.CornerRadius = set.Vm.TargetCornerRadius;
        Settle();
        set.Window.SettleForSnapshot();
        RenderElement((FrameworkElement)set.Window.Content, Koy.Core.Notch.NotchLayout.CanvasWidth, Koy.Core.Notch.NotchLayout.CanvasHeight, path);
    }

    /// <summary>
    /// Her önayar açık çentikte 8 sn oynarken sürecin CPU kullanımı (tek çekirdeğin yüzdesi). Uygulamadaki gibi yazılımla
    /// çizim zorlanır. Kaba ölçümdür: pencere ekran dışında, gerçek ekran bileşimi dahil değil.
    /// </summary>
    private static void MeasureEffects()
    {
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var ids = new List<string?> { null };
        ids.AddRange(Koy.Core.Notch.LiveBackgroundPresets.All.Select(p => p.Id));
        ids.Add(null);
        // İlk tur ısınma (JIT); ölçüm ikinci turdan.
        ids.Insert(0, Koy.Core.Notch.LiveBackgroundPresets.DefaultId);
        foreach (var id in ids)
        {
            // Prizdeki pil: pille çalışırken pil tasarrufu hareketi durdurur, ölçüm hareketsiz kareyi ölçerdi.
            // Müziksiz: ses çubukları ve ilerleme saati ölçüme karışmasın.
            var set = MakeNotch(music: false, liveBackground: id, power: new FakePower(charging: true));
            set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
            var content = (FrameworkElement)set.Window.Content;
            set.Window.Content = null;
            var shape = (Koy.App.Features.Notch.NotchShape)set.Window.FindName("Notch");
            shape.Width = Koy.Core.Notch.NotchLayout.ExpandedWidth;
            shape.Height = Koy.Core.Notch.NotchLayout.ExpandedHeight;
            var host = new Window
            {
                Content = content, DataContext = set.Vm, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, ShowActivated = false, Left = -30000, Top = -30000,
                Width = Koy.Core.Notch.NotchLayout.CanvasWidth, Height = Koy.Core.Notch.NotchLayout.CanvasHeight,
            };
            host.Show();
            Settle();

            var proc = System.Diagnostics.Process.GetCurrentProcess();
            proc.Refresh();
            var cpu0 = proc.TotalProcessorTime;
            var wall = System.Diagnostics.Stopwatch.StartNew();
            var frame = new System.Windows.Threading.DispatcherFrame();
            var stop = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            stop.Tick += (_, _) => { stop.Stop(); frame.Continue = false; };
            stop.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            proc.Refresh();
            var percent = (proc.TotalProcessorTime - cpu0).TotalMilliseconds / wall.Elapsed.TotalMilliseconds * 100;
            Console.WriteLine($"{id ?? "(kapalı)",-12} {percent,6:F1} %");

            host.Close();
            set.Vm.Dispose();
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool QueryProcessCycleTime(nint process, out ulong cycles);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool QueryThreadCycleTime(nint thread, out ulong cycles);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern nint GetCurrentThread();

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern nint OpenThread(uint access, bool inherit, uint threadId);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [System.Runtime.InteropServices.DllImport("ntdll.dll")]
    private static extern int NtQueryInformationThread(nint thread, int infoClass, out nint info, int length, nint returnLength);

    // İş parçacığının başlangıç adresinin modülü (+ofset): hangi DLL'in iş parçacığı olduğunu gösterir.
    private static string ThreadModule(int id)
    {
        var h = OpenThread(0x0040, false, (uint)id);
        // Açılamıyorsa ölçüm bitmeden kapanmış: çoğunlukla boşta kalınca çıkan JIT arka plan derleyicisi.
        if (h == 0)
            return "kapandı";
        try
        {
            if (NtQueryInformationThread(h, 9, out var start, nint.Size, 0) != 0)
                return "?";
            foreach (System.Diagnostics.ProcessModule m in System.Diagnostics.Process.GetCurrentProcess().Modules)
            {
                var b = m.BaseAddress;
                if (start >= b && start < b + m.ModuleMemorySize)
                    return $"{m.ModuleName}+0x{(long)(start - b):X}";
            }
            return $"0x{(long)start:X}";
        }
        finally
        {
            CloseHandle(h);
        }
    }

    // İş parçacığı başına döngü sayacı (kimlik → döngü). Ek yükün UI'da mı çizim iş parçacığında mı olduğunu ayırır.
    private static Dictionary<int, ulong> ThreadCycles()
    {
        var map = new Dictionary<int, ulong>();
        foreach (System.Diagnostics.ProcessThread t in System.Diagnostics.Process.GetCurrentProcess().Threads)
        {
            var h = OpenThread(0x0800, false, (uint)t.Id);
            if (h == 0)
                continue;
            if (QueryThreadCycleTime(h, out var c))
                map[t.Id] = c;
            CloseHandle(h);
        }
        return map;
    }

    /// <summary>
    /// Çentik açılış/kapanış hareketinin işlemci ve bellek ölçümü (<c>--scene grafit-olcum</c> / <c>klasik-olcum</c>): gerçek
    /// NotchWindow ekranın üstünde gösterilir (yazılımla çizim, katmanlı pencere), sahte servislerle Ana sayfaya 12 kez açılıp
    /// kapanır. İşlemci süreç döngü sayacıyla (tek çekirdekte kalibre), animasyonun başından yay durana kadar; bellek özel
    /// çalışma kümesi. Her görünüm ayrı süreçte ölçülmeli (bellek karşılaştırması). Sonuç <c>out/&lt;scene&gt;.json</c>.
    /// </summary>
    private static void MeasureNotchMotion(string outDir, Koy.Core.Notch.NotchStyleMode style)
    {
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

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

        // Sahte tanıtıcı (-1): geçici Process nesnesinin tanıtıcısı sonlandırıcıda kapanabilir.
        var handle = (nint)(-1);
        double CpuMs()
        {
            QueryProcessCycleTime(handle, out var c);
            return c / cyclesPerMs;
        }

        static double PrivateMb() => Math.Round(Koy.Platform.Diagnostics.ProcessMemory.GetPrivateWorkingSetBytes() / 1048576.0, 1);

        void Pump(TimeSpan duration)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = duration };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        double IdlePct(TimeSpan duration)
        {
            var c0 = CpuMs();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Pump(duration);
            return Math.Round((CpuMs() - c0) / sw.Elapsed.TotalMilliseconds * 100, 2);
        }

        // İş parçacığı başına döngü (ms): ek yükün UI'da mı, WPF çizim iş parçacığında mı, JIT'te mi olduğunu ayırır.
        Dictionary<int, double>? threadMs = null;
        (double Ms, double Pct, int Frames) Animate(Action start, NotchSet set, int minMs = 0)
        {
            var frames = 0;
            void Count(object? s, EventArgs e) => frames++;
            System.Windows.Media.CompositionTarget.Rendering += Count;
            var t0 = threadMs is null ? null : ThreadCycles();
            var c0 = CpuMs();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            start();
            // Yay durana kadar (en çok 2 sn); her 5 ms'de kuyruğu boşalt.
            Pump(TimeSpan.FromMilliseconds(30));
            while ((set.Window.IsAnimating || sw.ElapsedMilliseconds < minMs) && sw.ElapsedMilliseconds < 2000)
                Pump(TimeSpan.FromMilliseconds(5));
            var ms = sw.Elapsed.TotalMilliseconds;
            var cpu = CpuMs() - c0;
            if (t0 is not null && threadMs is not null)
                foreach (var (id, c) in ThreadCycles())
                    threadMs[id] = threadMs.GetValueOrDefault(id) + (c - t0.GetValueOrDefault(id)) / cyclesPerMs;
            System.Windows.Media.CompositionTarget.Rendering -= Count;
            return (Math.Round(ms), Math.Round(cpu / ms * 100, 1), frames);
        }

        // Prizde: pilde "pil tasarrufunda hareketi azalt" yayı atlatır, ölçülecek hareket kalmaz.
        var set = MakeNotch(music: false, notchStyle: style, power: new FakePower(86, ac: true));
        set.Window.Show();
        Pump(TimeSpan.FromSeconds(4));
        var results = new Dictionary<string, object>
        {
            ["look"] = Koy.Core.Notch.NotchStyle.IsFloating(style) ? "yuzen" : "yapisik",
            ["tieredPgo"] = Environment.GetEnvironmentVariable("DOTNET_TieredPGO") is { } pgoEnv ? pgoEnv != "0"
                : !AppContext.TryGetSwitch("System.Runtime.TieredPGO", out var pgo) || pgo,
            ["cyclesPerMs"] = Math.Round(cyclesPerMs),
            ["refreshHz"] = Math.Round(1000.0 / Math.Max(1, MeasureFrameMs())),
            ["idleCollapsedCpuPct"] = IdlePct(TimeSpan.FromSeconds(5)),
            ["idleCollapsedPrivateMb"] = PrivateMb(),
        };

        // Tur 0 ilk yerleşim. 1–12 "soğuk": sürecin ilk açılışları; katmanlı JIT arka planda WPF ve Koy yöntemlerini yeniden
        // derliyor (ölçüm 2026-11-29: ilk turlarda tek başına çekirdeğin %20–60'ı). 13–24 "ılık": JIT durulmuş, kalıcı maliyet.
        const int ColdRounds = 13, WarmRounds = 12;
        var opens = new List<(double Ms, double Pct, int Frames)>();
        var closes = new List<(double Ms, double Pct, int Frames)>();
        var openIdle = new List<double>();
        var coldThreads = new Dictionary<int, double>();
        var warmThreads = new Dictionary<int, double>();
        double openMb = 0;
        for (var i = 0; i < ColdRounds + WarmRounds; i++)
        {
            threadMs = i == 0 ? null : i < ColdRounds ? coldThreads : warmThreads;
            opens.Add(Animate(() => set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home), set));
            threadMs = null;
            Pump(TimeSpan.FromMilliseconds(400));
            openIdle.Add(IdlePct(TimeSpan.FromSeconds(2)));
            openMb = Math.Max(openMb, PrivateMb());
            closes.Add(Animate(() => set.Vm.Controller.OnClick(), set));
            Pump(TimeSpan.FromMilliseconds(600));
        }

        static Dictionary<string, object> Summary(IEnumerable<(double Ms, double Pct, int Frames)> rounds)
        {
            var list = rounds.ToList();
            var sorted = list.Select(x => x.Pct).OrderBy(x => x).ToList();
            return new Dictionary<string, object>
            {
                ["meanPct"] = Math.Round(list.Sum(x => x.Pct * x.Ms) / list.Sum(x => x.Ms), 1),
                ["medianPct"] = sorted[sorted.Count / 2],
                ["p90Pct"] = sorted[(int)(sorted.Count * 0.9)],
                ["medianMs"] = list.Select(x => x.Ms).OrderBy(x => x).ElementAt(list.Count / 2),
                ["meanFps"] = Math.Round(list.Average(x => x.Frames / (x.Ms / 1000)), 1),
            };
        }

        // Tek çekirdeğin yüzdesi. UI iş parçacığı "ui"; diğerleri başlangıç modülüyle (wpfgfx = WPF çizim, coreclr = JIT ya da GC).
        var uiId = (int)GetCurrentThreadId();
        Dictionary<string, object> Threads(Dictionary<int, double> map, List<(double Ms, double Pct, int Frames)> rounds)
        {
            var wall = rounds.Sum(x => x.Ms);
            return map.Where(x => x.Value / wall >= 0.005).OrderByDescending(x => x.Value).Take(5)
                .ToDictionary(x => x.Key == uiId ? "ui" : ThreadModule(x.Key) + "#" + x.Key, x => (object)Math.Round(x.Value / wall * 100, 1));
        }

        var cold = opens.Skip(1).Take(ColdRounds - 1).ToList();
        var warm = opens.Skip(ColdRounds).ToList();
        results["open"] = Summary(cold);
        results["close"] = Summary(closes.Skip(1).Take(ColdRounds - 1));
        results["openWarm"] = Summary(warm);
        results["closeWarm"] = Summary(closes.Skip(ColdRounds));
        results["firstOpen"] = new[] { opens[0].Ms, opens[0].Pct };
        results["openThreadsPct"] = Threads(coldThreads, cold);
        results["openWarmThreadsPct"] = Threads(warmThreads, warm);

        // Teşhis (--sample-threads): soğuk turlarda en çok harcayan iki UI dışı iş parçacığının yığınları, hareket sürerken 10'ar sn.
        if (SampleThreads)
        {
            var hot = coldThreads.Where(x => x.Key != uiId).OrderByDescending(x => x.Value).Take(2).Select(x => x.Key).ToArray();
            var win = set.Window;
            var path = Path.Combine(outDir, (Koy.Core.Notch.NotchStyle.IsFloating(style) ? "yuzen" : "yapisik") + "-yigin.txt");
            var sampler = new Thread(() => File.WriteAllText(path, ThreadSampler.Report(hot, ThreadModule, () => win.IsAnimating))) { IsBackground = true };
            sampler.Start();
            while (sampler.IsAlive)
            {
                Animate(() => set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home), set);
                Animate(() => set.Vm.Controller.OnClick(), set);
            }
        }

        // Temel çizgi: açılış/kapanış animasyonu kapalı (anında), aynı süre penceresinde. Açılışın kendi işi (sayfa
        // servisleri, ilk yerleşim, simgeler) iki görünümde ortaktır; animasyonun payı = ölçülen − temel. JIT burada ılık.
        var window = (int)cold.Select(x => x.Ms).OrderBy(x => x).ElementAt(cold.Count / 2);
        Koy.App.Resources.Motion.Refresh(new AppSettings { Appearance = new AppearanceSettings { Motion = new Koy.Core.Settings.MotionSettings { NotchOpenClose = false, TabTransitions = false } } });
        var baseOpens = new List<(double Ms, double Pct, int Frames)>();
        var baseCloses = new List<(double Ms, double Pct, int Frames)>();
        for (var i = 0; i < 13; i++)
        {
            baseOpens.Add(Animate(() => set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home), set, window));
            Pump(TimeSpan.FromMilliseconds(400));
            baseCloses.Add(Animate(() => set.Vm.Controller.OnClick(), set, window));
            Pump(TimeSpan.FromMilliseconds(600));
        }

        Koy.App.Resources.Motion.Refresh(new AppSettings());
        var baseOpen = Summary(baseOpens.Skip(1));
        var baseClose = Summary(baseCloses.Skip(1));
        results["baselineOpen"] = baseOpen;
        results["baselineClose"] = baseClose;
        static double Mean(Dictionary<string, object> summary) => (double)summary["meanPct"];
        results["animationOnlyOpenPct"] = Math.Round(Mean(Summary(cold)) - Mean(baseOpen), 1);
        results["animationOnlyClosePct"] = Math.Round(Mean(Summary(closes.Skip(1).Take(ColdRounds - 1))) - Mean(baseClose), 1);
        results["animationOnlyOpenWarmPct"] = Math.Round(Mean(Summary(warm)) - Mean(baseOpen), 1);
        results["animationOnlyCloseWarmPct"] = Math.Round(Mean(Summary(closes.Skip(ColdRounds))) - Mean(baseClose), 1);
        results["openIdleCpuPct"] = Math.Round(openIdle.Skip(1).Average(), 2);
        results["openPrivateMbMax"] = openMb;
        Pump(TimeSpan.FromSeconds(3));
        results["afterCloseIdleCpuPct"] = IdlePct(TimeSpan.FromSeconds(5));
        results["afterClosePrivateMb"] = PrivateMb();
        results["heavyD3d"] = System.Diagnostics.Process.GetCurrentProcess().Modules.Cast<System.Diagnostics.ProcessModule>()
            .Select(m => m.ModuleName).Where(n => n.StartsWith("d3d9on12", StringComparison.OrdinalIgnoreCase) || n.StartsWith("d3d12", StringComparison.OrdinalIgnoreCase))
            .Distinct().ToArray();

        set.Window.Close();
        set.Vm.Dispose();
        var json = System.Text.Json.JsonSerializer.Serialize(results, IndentedJson);
        File.WriteAllText(Path.Combine(outDir, (Koy.Core.Notch.NotchStyle.IsFloating(style) ? "yuzen" : "yapisik") + "-olcum.json"), json);
        Console.WriteLine(json);
    }

    private static readonly System.Text.Json.JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    // Ekran yenileme aralığı (ms): 400 ms boyunca kare zamanlarının ortalama aralığı.
    private static double MeasureFrameMs()
    {
        var times = new List<TimeSpan>();
        void Tick(object? s, EventArgs e) => times.Add(((System.Windows.Media.RenderingEventArgs)e).RenderingTime);
        System.Windows.Media.CompositionTarget.Rendering += Tick;
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        System.Windows.Media.CompositionTarget.Rendering -= Tick;
        var distinct = times.Distinct().ToList();
        return distinct.Count < 2 ? 16.7 : (distinct[^1] - distinct[0]).TotalMilliseconds / (distinct.Count - 1);
    }

    /// <summary>Canlı arka plan önayarları: her biri açık çentiğin Ana sayfasında, müzik çalarken (hareketsiz kare).</summary>
    private static void RenderEffects(string outDir, string prefix, string theme)
    {
        foreach (var preset in Koy.Core.Notch.LiveBackgroundPresets.All)
        {
            var set = MakeNotch(music: true, liveBackground: preset.Id);
            set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
            // Arka plan yalnız görünür öğede çizilir (AGENTS #5). Çentik penceresi ekranın üstüne yerleşip en üstte durduğu
            // için gösterilmez; içeriği ekran dışındaki sade bir pencereye taşınır.
            var content = (FrameworkElement)set.Window.Content;
            set.Window.Content = null;
            var host = new Window
            {
                Content = content, DataContext = set.Vm, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, ShowActivated = false, Left = -30000, Top = -30000,
                Width = Koy.Core.Notch.NotchLayout.CanvasWidth, Height = Koy.Core.Notch.NotchLayout.CanvasHeight,
            };
            var shape = (Koy.App.Features.Notch.NotchShape)set.Window.FindName("Notch");
            shape.Width = Koy.Core.Notch.NotchLayout.ExpandedWidth;
            shape.Height = Koy.Core.Notch.NotchLayout.ExpandedHeight;
            shape.CornerRadius = Koy.Core.Notch.NotchStyle.CornerRadius(set.Vm.Settings.Notch.Style, Koy.Core.Notch.NotchSurface.Expanded, shape.Height, 34);
            host.Show();
            Settle();
            RenderElement(content, Koy.Core.Notch.NotchLayout.CanvasWidth, Koy.Core.Notch.NotchLayout.CanvasHeight,
                Path.Combine(outDir, $"{prefix}-{theme}-efekt-{preset.Id}.png"));
            host.Close();
            set.Vm.Dispose();
        }
    }

    /// <summary>
    /// Video önayarlarının 4 sn'lik döngüsünü açık çentikte (Ana) kare kare çizer: &lt;out&gt;/&lt;önayar&gt;/f000.png…
    /// Video kendi hızında oynar, kareler gerçek zamanda 1/fps aralıkla yakalanır (çizim yavaşsa aralık hafif kayabilir).
    /// README ve site için GIF / video üretmekte kullanılır.
    /// </summary>
    private static void RenderEffectVideos(string outDir, string? only, int fps)
    {
        // Bütün önayarlar birkaç dakika sürer; saat ilk değerde sabit tutulur ki GIF'te atlamasın.
        string? clock = null;
        foreach (var preset in Koy.Core.Notch.LiveBackgroundPresets.All)
        {
            if (preset.VideoFile is null || (only is not null && !only.Split(',').Contains(preset.Id)))
                continue;
            var set = MakeNotch(music: true, liveBackground: preset.Id);
            set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
            set.Vm.ShowHomePageCommand.Execute(Koy.Core.Notch.NotchHomePage.Home);
            var content = (FrameworkElement)set.Window.Content;
            set.Window.Content = null;
            var host = new Window
            {
                Content = content, DataContext = set.Vm, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, ShowActivated = false, Left = -30000, Top = -30000,
                Width = Koy.Core.Notch.NotchLayout.CanvasWidth, Height = Koy.Core.Notch.NotchLayout.CanvasHeight,
            };
            var shape = (Koy.App.Features.Notch.NotchShape)set.Window.FindName("Notch");
            shape.Width = Koy.Core.Notch.NotchLayout.ExpandedWidth;
            shape.Height = Koy.Core.Notch.NotchLayout.ExpandedHeight;
            shape.CornerRadius = Koy.Core.Notch.NotchStyle.CornerRadius(set.Vm.Settings.Notch.Style, Koy.Core.Notch.NotchSurface.Expanded, shape.Height, 34);
            host.Show();
            Settle();

            // Video artık MediaElement değil, LiveBackgroundHost'un kendi kare okuyucusuyla (IVideoFrameReader) oynuyor;
            // konum elle ayarlanamaz. Dispatcher gerçek zamanda pompalanır ve kareler 1/fps aralıkla yakalanır.
            var host2 = FindDescendant<Koy.App.Features.Notch.LiveBackground.LiveBackgroundHost>(content);
            if (host2 is null)
            {
                Console.WriteLine($"{preset.Id}: video yok, atlandı");
            }
            else
            {
                var dir = Path.Combine(outDir, preset.Id);
                Directory.CreateDirectory(dir);
                // Ekran dışı pencerede oynatma kararı durağan kareye düşer; kayıt için oynatma zorlanır.
                host2.Mode = Koy.Core.Notch.LiveBackgroundPlaybackMode.Animate;
                PumpFor(TimeSpan.FromMilliseconds(600)); // ilk kare çözülsün
                var frames = 4 * fps;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (var i = 0; i < frames; i++)
                {
                    PumpFor(TimeSpan.FromSeconds((double)i / fps) - watch.Elapsed);
                    clock ??= set.Vm.Status.CurrentTime;
                    set.Vm.Status.CurrentTime = clock;
                    RenderElement(content, Koy.Core.Notch.NotchLayout.CanvasWidth, Koy.Core.Notch.NotchLayout.CanvasHeight,
                        Path.Combine(dir, $"f{i:000}.png"));
                }
            }
            host.Close();
            set.Vm.Dispose();
        }
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found)
                return found;
            if (FindDescendant<T>(child) is { } deeper)
                return deeper;
        }
        return null;
    }

    /// <summary>Geri al şeridinin konumu (--scene geri-al): Takvim ve Odak sayfalarında bir kayıt silinmiş, şerit görünür.</summary>
    private static void RenderUndoStripScenes(Func<string, string> name)
    {
        var set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Calendar);
        var day = DateOnly.FromDateTime(DateTime.Today);
        var ev = set.Vm.Calendar.Events.Book.Add(Sample.T("Toplantı", "Meeting"), day, new TimeOnly(10, 0));
        Flush();
        set.Vm.Calendar.DeleteEventCommand.Execute(ev!.Id);
        Flush();
        ShotNotch(set, name("geri-al-takvim"), expanded: true);
        set.Vm.Dispose();

        set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Focus);
        Flush();
        set.Vm.Focus.Tasks!.RemoveCommand.Execute(set.Vm.Focus.Tasks!.Rows[1]);
        Flush();
        ShotNotch(set, name("geri-al-odak"), expanded: true);
        set.Vm.Dispose();
    }

    /// <summary>Müzik çubuğunda sürükleyerek sarma (--scene muzik-sarma): sürükleme anı, balon süreyi gösterir.</summary>
    private static void RenderScrubScenes(Func<string, string> name)
    {
        var set = MakeNotch(music: true);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        set.Vm.ShowHomePageCommand.Execute(Koy.Core.Notch.NotchHomePage.Music);
        Flush();
        // Panel görsel ağaca ilk çizimde girer: önce sürüklemesiz kare (karşılaştırma için), sonra sürükleme anı.
        ShotNotch(set, name("muzik-sarma-onceki"), expanded: true);
        if (FindDescendant<Koy.App.Features.Home.HomePanel>((DependencyObject)set.Window.Content) is { } home)
        {
            home.ShowScrubForSnapshot(0.62);
            Flush();
            ShotNotch(set, name("muzik-sarma"), expanded: true);
            set.Vm.Music.CancelScrub();
        }
        set.Vm.Dispose();
    }

    /// <summary>
    /// Ekran görüntüsü kartı (--scene ekran-karti): geçici bir PNG'den küçük resim, dosya adı ve üç eylem. Gerçek ekran
    /// görüntüsü klasörüne ve izleyiciye dokunulmaz; kart doğrudan göstergeden açılır.
    /// </summary>
    private static void RenderScreenshotCardScenes(Func<string, string> name)
    {
        var dir = Path.Combine(Path.GetTempPath(), "koy-uisnap-shot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, Sample.T("Ekran görüntüsü 2026-11-28 101530.png", "Screenshot 2026-11-28 101530.png"));
            WriteSamplePng(file);

            var set = MakeNotch(music: false);
            var thumbnail = Koy.App.Features.Notch.OSD.ScreenshotThumbnail.Load(file);
            var card = Koy.Core.Screenshots.ScreenshotCardModel.Build(file, new Koy.Core.Screenshots.ScreenshotCardLabels(
                Koy.App.Resources.Strings.Get("ScreenshotCardAddToShelf"),
                Koy.App.Resources.Strings.Get("ScreenshotCardOpen"),
                Koy.App.Resources.Strings.Get("ScreenshotCardShowInFolder")));
            set.Vm.Osd.ShowCard(card, TimeSpan.FromHours(1), thumbnail);

            var shape = (Koy.App.Features.Notch.NotchShape)set.Window.FindName("Notch");
            shape.Width = Koy.Core.Notch.NotchLayout.CardWidth;
            shape.Height = Koy.Core.Notch.NotchLayout.CardHeight;
            shape.CornerRadius = Koy.Core.Notch.NotchSizePolicy.CardPinnedRadius;
            Settle();
            RenderElement((FrameworkElement)set.Window.Content, Koy.Core.Notch.NotchLayout.CanvasWidth, Koy.Core.Notch.NotchLayout.CanvasHeight, name("ekran-karti"));
            set.Vm.Dispose();
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    // Küçük resim için renkli, ayrıntılı bir 1920x1080 örnek (içeriği önemsiz; boyut gerçek bir ekran görüntüsünü taklit eder).
    private static void WriteSamplePng(string path)
    {
        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new System.Windows.Media.LinearGradientBrush(
                System.Windows.Media.Color.FromRgb(30, 60, 120), System.Windows.Media.Color.FromRgb(240, 140, 60), 35), null, new Rect(0, 0, 1920, 1080));
            dc.DrawRoundedRectangle(System.Windows.Media.Brushes.White, null, new Rect(160, 120, 1100, 700), 24, 24);
            dc.DrawRoundedRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(70, 130, 220)), null, new Rect(200, 160, 420, 120), 16, 16);
            for (var i = 0; i < 6; i++)
                dc.DrawRoundedRectangle(System.Windows.Media.Brushes.LightGray, null, new Rect(200, 320 + i * 70, 900 - i * 80, 36), 8, 8);
        }

        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(1920, 1080, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    /// <summary>Çentik erişilebilirliği ve güvenli silme sahneleri (--scene centik-erisim): hızlı çalışır, tam centik sahnesini beklemeden.</summary>
    private static void RenderNotchAccessibilityScenes(Func<string, string> name)
    {
        var shelfItems = new[]
        {
            new Koy.Core.Shelf.ShelfItem("1", Sample.T("sunum.pdf", "slides.pdf"), Sample.T(@"C:\Belgeler\sunum.pdf", @"C:\Documents\slides.pdf"), Koy.Core.Shelf.ShelfItemKind.File, DateTimeOffset.Now),
            new Koy.Core.Shelf.ShelfItem("2", Sample.T("notlar", "notes"), Sample.T(@"C:\Belgeler\notlar", @"C:\Documents\notes"), Koy.Core.Shelf.ShelfItemKind.Directory, DateTimeOffset.Now),
        };

        // Çentik erişilebilirliği ve güvenli silme: form hatası, Geri al şeridi, düşük pil ve şarj (varsayılan "Saat ve pil" kipi).
        var set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Calendar);
        set.Vm.Calendar.NewEventTitle = "";
        set.Vm.Calendar.AddEventCommand.Execute(null);
        ShotNotch(set, name("takvim-hata-baslik"), expanded: true);
        set.Vm.Calendar.NewEventTitle = Sample.T("Toplantı", "Meeting");
        set.Vm.Calendar.NewEventTime = "25:99";
        set.Vm.Calendar.AddEventCommand.Execute(null);
        ShotNotch(set, name("takvim-hata-saat"), expanded: true);
        set.Vm.Dispose();

        set = MakeNotch(music: false, shelfItems, power: new FakePower(12));
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Shelf);
        set.Vm.Shelf.ClearAllCommand.Execute(null);
        Flush();
        ShotNotch(set, name("raf-geri-al-pil-dusuk"), expanded: true);
        set.Vm.Dispose();

        set = MakeNotch(music: false, power: new FakePower(12));
        ShotNotch(set, name("kapali-pil-dusuk"), expanded: false);
        set.Vm.Dispose();
        set = MakeNotch(music: false, power: new FakePower(64, charging: true));
        ShotNotch(set, name("kapali-pil-sarj"), expanded: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        ShotNotch(set, name("ana-pil-sarj"), expanded: true);
        set.Vm.Dispose();
    }

    private static void ShowSettingsTopic(KoyWindow win, int page, int sub)
    {
        // Konular artık bağımsız açılır. Önceki görüntünün konusu açık kalmasın.
        foreach (var topic in win.Graphite.Expanders.Where(e => e.IsExpanded))
            topic.Collapse(animate: false);
        win.ViewModel.SelectPage(page);
        win.ViewModel.SelectSubTab(page, sub);
        win.Graphite.RevealSubTabs(page);
    }

    /// <summary>
    /// Ayar sayfalarının tam boy görüntüleri: Dock (kapsül ve tam genişlik, üç konu) ve Çentik (dört ana konu). Ayarlar geçici dosyada;
    /// sayfa kaydırması kapalı, pencere içeriğe göre uzar. Dosya adı: ayar-{sayfa}-{durum}-{alt sekme}. <c>--scene ayar</c>.
    /// </summary>
    private static void RenderSettingsPages(string outDir, string prefix, string theme)
    {
        // "tam": 0.3 Grafit şerit (sağda sistem alanı), "tam-dikey": dikey kenarda bugünkü çubuk (Grafit tasarımı yok).
        foreach (var (label, style, edge) in new[]
                 {
                     ("kapsul", DockStyleMode.FloatingCapsule, DockEdge.Bottom), ("tam", DockStyleMode.FullWidth, DockEdge.Bottom), ("tam-dikey", DockStyleMode.FullWidth, DockEdge.Left),
                 })
        {
            var temp = Path.Combine(Path.GetTempPath(), "koy-uisnap-ayar-" + Guid.NewGuid().ToString("N") + ".json");
            var store = new SettingsStore(temp);
            store.Save(new AppSettings
            {
                General = new GeneralSettings { FirstRunCompleted = true },
                Appearance = new AppearanceSettings { Material = Material },
                Dock = new DockSettings { Style = style, Edge = edge }
            });
            try
            {
                var vm = new KoyWindowViewModel(store);
                var win = new KoyWindow(vm);
                if (win.FindName("ContentScrollViewer") is System.Windows.Controls.ScrollViewer sv)
                    sv.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
                ((FrameworkElement)win.Content).Measure(new Size(880, double.PositiveInfinity));

                for (var sub = 0; sub < 3; sub++)
                {
                    ShowSettingsTopic(win, 2, sub);
                    RenderElement((FrameworkElement)win.Content, 880, 1500, Path.Combine(outDir, $"{prefix}-{theme}-ayar-dock-{label}-{sub}.png"));
                }

                if (style == DockStyleMode.FloatingCapsule)
                {
                    for (var sub = 0; sub < 4; sub++)
                    {
                        ShowSettingsTopic(win, 1, sub);
                        RenderElement((FrameworkElement)win.Content, 880, 1500, Path.Combine(outDir, $"{prefix}-{theme}-ayar-centik-{sub}.png"));
                    }
                }
            }
            finally
            {
                try { File.Delete(temp); } catch (IOException) { }
            }
        }
    }

    /// <summary>Pil durumları: simge levhası, dock ve çentik (klasik boşta, halka, açık Ana sayfa). <c>--scene pil</c>.</summary>
    private static void RenderBattery(string outDir, string prefix, string theme)
    {
        BatterySnapshots.RenderSheet(outDir, prefix, theme, RenderElement);
        DockBarSnapshots.RenderBattery(outDir, prefix, theme, RenderElement);

        string Name(string n) => Path.Combine(outDir, $"{prefix}-{theme}-{n}.png");
        var ring = Koy.Core.Notch.IdleDisplayMode.RingClockDay;
        foreach (var (state, power) in BatterySnapshots.States)
        {
            var set = MakeNotch(music: false, power: power);
            ShotNotch(set, Name("centikpil-" + state), expanded: false);
            set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
            ShotNotch(set, Name("centikpil-ana-" + state), expanded: true);
            set.Vm.Dispose();

            set = MakeNotch(music: false, idleMode: ring, power: power);
            ShotNotch(set, Name("centikpil-halka-" + state), expanded: false);
            set.Vm.Dispose();
        }
    }

    /// <summary>Kontrol sayfası: normal, Bluetooth kapalı (bayat bağlı cihaz yok), bağlı cihaz yok. <c>--scene kontrol</c>.</summary>
    private static void RenderControl(string outDir, string prefix, string theme)
    {
        string Name(string n) => Path.Combine(outDir, $"{prefix}-{theme}-{n}.png");
        var set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.ControlCenter);
        Flush();
        ShotNotch(set, Name("kontrol"), expanded: true);
        set.Vm.Dispose();

        // Uyanık tut açık (elle): döşeme mavi dolar, alt satır "Açık".
        var keepAwake = new Koy.Core.Power.KeepAwakeController(new FakeExecutionState());
        keepAwake.SetManual(true);
        set = MakeNotch(music: false, keepAwake: keepAwake);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.ControlCenter);
        Flush();
        ShotNotch(set, Name("kontrol-uyanik-acik"), expanded: true);
        set.Vm.Dispose();
        keepAwake.Dispose();

        // Odak oturumu sırasında kendiliğinden (ayar açık): alt satır "Odak sırasında".
        var focusAwake = new Koy.Core.Power.KeepAwakeController(new FakeExecutionState(), autoDuringFocus: true);
        focusAwake.SetFocusRunning(true);
        set = MakeNotch(music: false, keepAwake: focusAwake);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.ControlCenter);
        Flush();
        ShotNotch(set, Name("kontrol-uyanik-odak"), expanded: true);
        set.Vm.Dispose();
        focusAwake.Dispose();

        // Bluetooth kapalı ama Windows eşleşmiş cihazı hâlâ "bağlı" bildiriyor (gerçek hata): kart boş olmalı.
        FakeRadio.BluetoothOff = true;
        try
        {
            set = MakeNotch(music: false);
            set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.ControlCenter);
            Flush();
            ShotNotch(set, Name("kontrol-bt-kapali"), expanded: true);
            set.Vm.Dispose();
        }
        finally
        {
            FakeRadio.BluetoothOff = false;
        }

        // Radyo açık ama hiçbir cihaz bağlı değil.
        set = MakeNotch(music: false, audioConnected: false, bluetoothNoneConnected: true);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.ControlCenter);
        Flush();
        ShotNotch(set, Name("kontrol-bagli-yok"), expanded: true);
        set.Vm.Dispose();
    }

    /// <summary>
    /// Açık çentiğin Ana sayfası (müzik yok): bütün kartlar açık ve hiç kart açık değil (boş durum: kart eklemeye yönlendirme).
    /// <c>--settings</c> verilirse kullanıcının ayarıyla (kopya) ek bir kare: <c>ana-ayar</c>. <c>--scene ana</c>.
    /// </summary>
    private static void RenderHome(string outDir, string prefix, string theme)
    {
        var set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        ShotNotch(set, Path.Combine(outDir, $"{prefix}-{theme}-ana.png"), expanded: true);
        set.Vm.Dispose();

        set = MakeNotch(music: false, homeCards: []);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        ShotNotch(set, Path.Combine(outDir, $"{prefix}-{theme}-ana-bos.png"), expanded: true);
        set.Vm.Dispose();

        // Bazı kartlar kapalı: yalnız Hava ve Hızlı başlat (sıra ayardaki sıradır).
        set = MakeNotch(music: false, homeCards: [Koy.Core.Notch.HomeCard.QuickLaunch, Koy.Core.Notch.HomeCard.Weather]);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        ShotNotch(set, Path.Combine(outDir, $"{prefix}-{theme}-ana-iki-kart.png"), expanded: true);
        set.Vm.Dispose();

        if (SettingsPath is not null)
        {
            set = MakeNotch(music: false);
            Console.WriteLine("  --settings kartlar: " + (set.Vm.Home.Cards.Count == 0 ? "(boş)" : string.Join(", ", set.Vm.Home.Cards)));
            set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
            ShotNotch(set, Path.Combine(outDir, $"{prefix}-{theme}-ana-ayar.png"), expanded: true);
            set.Vm.Dispose();
        }
    }

    private static void RenderNotchScenes(Func<string, string> name)
    {
        var shelfItems = new[]
        {
            new Koy.Core.Shelf.ShelfItem("1", Sample.T("sunum.pdf", "slides.pdf"), Sample.T(@"C:\Belgeler\sunum.pdf", @"C:\Documents\slides.pdf"), Koy.Core.Shelf.ShelfItemKind.File, DateTimeOffset.Now),
            new Koy.Core.Shelf.ShelfItem("2", Sample.T("ekran.png", "screen.png"), Sample.T(@"C:\Belgeler\ekran.png", @"C:\Documents\screen.png"), Koy.Core.Shelf.ShelfItemKind.File, DateTimeOffset.Now),
            new Koy.Core.Shelf.ShelfItem("3", Sample.T("notlar", "notes"), Sample.T(@"C:\Belgeler\notlar", @"C:\Documents\notes"), Koy.Core.Shelf.ShelfItemKind.Directory, DateTimeOffset.Now),
            new Koy.Core.Shelf.ShelfItem("4", Sample.T("Kopyalanan metin", "Copied text"), Sample.T("Kopyalanan metin", "Copied text"), Koy.Core.Shelf.ShelfItemKind.Text, DateTimeOffset.Now)
        };

        // Kapalı çentik: boşta, tarihli, müzik çalarken, zamanlayıcı çalışırken.
        var set = MakeNotch(music: false);
        ShotNotch(set, name("kapali"), expanded: false);
        set.Timers.Toggle(Koy.Core.Timers.FocusKind.Focus);
        Flush();
        ShotNotch(set, name("kapali-zamanlayici"), expanded: false);
        set.Vm.Dispose();

        set = MakeNotch(music: false, clockShowDate: true);
        ShotNotch(set, name("kapali-tarih"), expanded: false);
        set.Vm.Dispose();

        set = MakeNotch(music: true);
        ShotNotch(set, name("kapali-muzik"), expanded: false);
        set.Vm.Dispose();

        // Gizlilik noktaları (kamera ve mikrofon aktif)
        set = MakeNotch(music: false);
        set.Vm.UpdatePrivacyState(new Koy.Core.Privacy.PrivacyState(true, true, "CameraApp", "MicApp"));
        ShotNotch(set, name("kapali-gizlilik"), expanded: false);
        set.Vm.Dispose();

        // Saatli görev hatırlatması: "Tamamla" düğmeli kart (TaskReminderService ile aynı kart modeli).
        set = MakeNotch(music: false);
        set.Vm.Osd.ShowCard(
            new Koy.Core.Notch.NotchCard(Koy.Core.Notch.NotchCardKind.TaskReminder, Sample.T("Sunumu gönder", "Send the slides"), "",
                Sample.T("Tamamla", "Complete"), Header: Sample.T("Hatırlatma · 14:30", "Reminder · 14:30")),
            TimeSpan.FromMinutes(5));
        Flush();
        // Kart boyutu ShotNotch'ta yok: şekil elle kart ölçüsüne getirilir.
        var cardShape = (Koy.App.Features.Notch.NotchShape)set.Window.FindName("Notch");
        cardShape.Width = Koy.Core.Notch.NotchLayout.CardWidth;
        cardShape.Height = Koy.Core.Notch.NotchLayout.CardHeight;
        cardShape.CornerRadius = Koy.Core.Notch.NotchSizePolicy.CardPinnedRadius;
        Settle();
        RenderElement((FrameworkElement)set.Window.Content, Koy.Core.Notch.NotchLayout.CanvasWidth, Koy.Core.Notch.NotchLayout.CanvasHeight, name("hatirlatma-karti"));
        set.Vm.Dispose();

        // Halka pil ve gün/saat (#63): %43, düşük pil, şarjda, pilsiz kasa, zamanlayıcı, Peek, İngilizce.
        var ring = Koy.Core.Notch.IdleDisplayMode.RingClockDay;
        set = MakeNotch(music: false, idleMode: ring, power: new FakePower(43));
        ShotNotch(set, name("halka"), expanded: false);
        set.Vm.Controller.OnMouseEnter();
        Flush();
        ShotNotch(set, name("halka-peek"), expanded: false);
        set.Vm.Controller.OnMouseLeave();
        set.Vm.Controller.OnMouseLeaveTimeout();
        set.Timers.Toggle(Koy.Core.Timers.FocusKind.Focus);
        Flush();
        ShotNotch(set, name("halka-zamanlayici"), expanded: false);
        set.Vm.Dispose();
        set = MakeNotch(music: false, idleMode: ring, power: new FakePower(12));
        ShotNotch(set, name("halka-dusuk"), expanded: false);
        set.Vm.Dispose();
        set = MakeNotch(music: false, idleMode: ring, power: new FakePower(100, charging: true));
        ShotNotch(set, name("halka-sarj"), expanded: false);
        set.Vm.Dispose();
        set = MakeNotch(music: false, idleMode: ring, power: new FakePower(hasBattery: false));
        ShotNotch(set, name("halka-pilsiz"), expanded: false);
        set.Vm.Dispose();
        set = MakeNotch(music: false, idleMode: ring, power: new FakePower(43), language: "en");
        ShotNotch(set, name("halka-en"), expanded: false);
        set.Vm.Dispose();

        // Yüzen ada: kulaksız kapsül (pencerenin 9 DIP kayması canlı pencerede; burada yalnız şekil).
        set = MakeNotch(music: false, notchStyle: Koy.Core.Notch.NotchStyleMode.Floating);
        ShotNotch(set, name("yuzen-kapali"), expanded: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        ShotNotch(set, name("yuzen-acik"), expanded: true);
        set.Vm.Dispose();

        // Ana: müzik çalıyor / çalmıyor + çalışan zamanlayıcı satırı.
        set = MakeNotch(music: true);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        set.Vm.Music.SetSpectrumAllowed(true);
        set.Vm.Music.Spectrum.Push([0.3f, 0.55f, 0.8f, 0.45f, 0.9f, 0.7f, 0.35f, 0.6f, 0.85f, 1f, 0.5f, 0.3f, 0.45f, 0.75f, 0.9f, 0.6f, 0.35f, 0.7f, 0.85f, 0.45f, 0.3f, 0.5f, 0.7f, 0.35f]);
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        ShotNotch(set, name("ana-muzik"), expanded: true);
        // Müzik kartına tıklanınca: büyük kart Ana gövdesini kaplar.
        set.Vm.ShowHomePageCommand.Execute(Koy.Core.Notch.NotchHomePage.Home);
        ShotNotch(set, name("ana-muzik-buyuk"), expanded: true);
        // Müzik sayfası (D düzeni): üst çubuktaki nota düğmesi.
        set.Vm.ShowHomePageCommand.Execute(Koy.Core.Notch.NotchHomePage.Music);
        Flush();
        ShotNotch(set, name("muzik"), expanded: true);
        // Parça değişimi geçişi (#182): eski kapak sola gider, yeni kapak sağdan büyüyerek, başlık aşağıdan gelir.
        if (FindDescendant<Koy.App.Features.Home.HomePanel>((DependencyObject)set.Window.Content) is { } home)
        {
            var oldCover = new System.Windows.Media.Imaging.BitmapImage();
            oldCover.BeginInit();
            oldCover.StreamSource = new MemoryStream(FakeCover(300, 300, warm: true));
            oldCover.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            oldCover.EndInit();
            oldCover.Freeze();
            foreach (var p in new[] { 0.15, 0.35, 0.6, 0.85 })
            {
                home.TrackTransition.ShowFrame(oldCover, p);
                Flush();
                ShotNotch(set, name("muzik-gecis-" + (int)(p * 100)), expanded: true);
            }
            home.TrackTransition.ShowFrame(null, 1);
            // Açılışta kademeli giriş (#182): kapak, başlık, dalga, ilerleme, denetimler 50 ms arayla.
            foreach (var ms in new[] { 60, 140, 240 })
            {
                home.MusicEntrance.ShowFrame(ms / 1000.0);
                Flush();
                ShotNotch(set, name("muzik-acilis-" + ms), expanded: true);
            }
            home.MusicEntrance.Finish();
            // Ayna dalga (#182): ortada bas, kenarlarda tiz, kapak renginde.
            set.Vm.Music.SetSpectrumAllowed(true);
            set.Vm.Music.Spectrum.Push([0.95f, 0.85f, 0.9f, 0.7f, 0.75f, 0.6f, 0.55f, 0.65f, 0.5f, 0.45f, 0.5f, 0.4f, 0.35f, 0.4f, 0.3f, 0.35f, 0.25f, 0.3f, 0.2f, 0.25f, 0.2f, 0.15f, 0.2f, 0.1f]);
            Flush();
            ShotNotch(set, name("muzik-dalga"), expanded: true);
            // Plak modu (#182): kapak etiket olur, kol plağın yanında.
            set.Vm.Music.SetVinyl(true);
            Flush();
            ShotNotch(set, name("muzik-plak"), expanded: true);
            set.Vm.Music.SetVinyl(false);
            // Sözler açık (#182): etkin satır ortada, öbürleri uzaklığa göre soluk.
            set.Vm.Music.Lyrics.SetAllowed(true);
            Settle();
            FindDescendant<Koy.App.Features.Music.LyricsView>(home)?.SnapForSnapshot();
            ShotNotch(set, name("muzik-sozler"), expanded: true);
            set.Vm.Music.Lyrics.SetAllowed(false);
        }
        set.Vm.Dispose();

        // Müzik kartı stilleri (#66): Albüm kapağı (küçük ve büyük kart) ve Düz.
        foreach (var style in new[] { Koy.Core.Media.MusicCardStyle.Artwork, Koy.Core.Media.MusicCardStyle.Neutral })
        {
            set = MakeNotch(music: true);
            set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
            set.Vm.Music.SetCardStyle(style);
            Flush();
            ShotNotch(set, name("ana-muzik-" + style.ToString().ToLowerInvariant()), expanded: true);
            set.Vm.ShowHomePageCommand.Execute(Koy.Core.Notch.NotchHomePage.Home);
            ShotNotch(set, name("ana-muzik-" + style.ToString().ToLowerInvariant() + "-buyuk"), expanded: true);
            set.Vm.Dispose();
        }

        // Video kapağı (Chrome/YouTube Windows'a ~150×83 verir): kırpılmadan tamamı, arkada bulanık hâli.
        set = MakeNotch(music: true, wideCover: true);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        set.Vm.ShowHomePageCommand.Execute(Koy.Core.Notch.NotchHomePage.Music);
        ShotNotch(set, name("ana-muzik-video"), expanded: true);
        set.Vm.ShowHomePageCommand.Execute(Koy.Core.Notch.NotchHomePage.Home);
        ShotNotch(set, name("ana-muzik-video-buyuk"), expanded: true);
        set.Vm.Dispose();

        set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        ShotNotch(set, name("ana-bos"), expanded: true);
        set.Timers.Toggle(Koy.Core.Timers.FocusKind.Focus);
        Thread.Sleep(1100);
        Flush();
        ShotNotch(set, name("ana-bos-zamanlayici"), expanded: true);

        // Odak: Odak (çalışıyor), Mola, Sayaç, Kronometre (turlarla).
        set.Vm.Controller.GoToPanel(Koy.Core.Notch.NotchPanel.Focus);
        ShotNotch(set, name("odak"), expanded: true);
        set.Vm.Focus.Tasks!.SetScopeCommand.Execute(Koy.Core.Tasks.TaskScope.Week);
        ShotNotch(set, name("odak-gorevler-hafta"), expanded: true);
        set.Vm.Focus.Tasks!.SetScopeCommand.Execute(Koy.Core.Tasks.TaskScope.Day);
        set.Vm.Focus.SelectTabCommand.Execute(Koy.Core.Timers.FocusKind.Break);
        ShotNotch(set, name("odak-mola"), expanded: true);
        set.Vm.Focus.SelectTabCommand.Execute(Koy.Core.Timers.FocusKind.Countdown);
        ShotNotch(set, name("odak-sayac"), expanded: true);
        set.Vm.Focus.SelectTabCommand.Execute(Koy.Core.Timers.FocusKind.Stopwatch);
        set.Vm.Focus.ToggleCommand.Execute(null);
        Thread.Sleep(1300);
        set.Vm.Focus.LapCommand.Execute(null);
        Thread.Sleep(700);
        set.Vm.Focus.LapCommand.Execute(null);
        Flush();
        ShotNotch(set, name("odak-kronometre"), expanded: true);
        set.Vm.Dispose();

        // Pano, Sistem, Takvim (ay, hafta, gün).
        set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Clipboard);
        ShotNotch(set, name("pano"), expanded: true);
        set.Vm.Dispose();

        set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.System);
        ShotNotch(set, name("sistem"), expanded: true);
        // "RAM temizle" sonucu: halkanın altındaki satırda, düğme o sırada soluk.
        // Dispatcher üzerinden: gerçek tıklamadaki gibi await arayüz iş parçacığına dönsün.
        var systemVm = set.Vm.SystemStats;
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => systemVm.CleanMemoryCommand.Execute(null));
        Flush();
        ShotNotch(set, name("sistem-temizlendi"), expanded: true);
        set.Vm.Dispose();

        // Sekmeden dönüş: servis yeni kurulur, yalnız anlık değerler (RAM) hazırdır; CPU ve hız son bilinen değerle görünür.
        var instant = false;
        set = MakeNotch(music: false, statsFactory: () => new FakeSystemStats(instantOnly: instant));
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.System);
        set.Vm.Controller.GoToPanel(Koy.Core.Notch.NotchPanel.Shelf);
        instant = true;
        set.Vm.Controller.GoToPanel(Koy.Core.Notch.NotchPanel.System);
        ShotNotch(set, name("sistem-geri-donus"), expanded: true);
        set.Vm.Controller.GoToPanel(Koy.Core.Notch.NotchPanel.Home);
        ShotNotch(set, name("ana-geri-donus"), expanded: true);
        set.Vm.Dispose();

        // İlk açılış: hiç oran yokken CPU ve hız "–", RAM hemen dolu.
        set = MakeNotch(music: false, statsFactory: () => new FakeSystemStats(instantOnly: true));
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.System);
        ShotNotch(set, name("sistem-ilk-acilis"), expanded: true);
        set.Vm.Dispose();

        set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Calendar);
        ShotNotch(set, name("takvim-ay"), expanded: true);
        set.Vm.Calendar.SetViewCommand.Execute(Koy.Core.Calendar.CalendarViewMode.Week);
        ShotNotch(set, name("takvim-hafta"), expanded: true);
        set.Vm.Calendar.SetViewCommand.Execute(Koy.Core.Calendar.CalendarViewMode.Day);
        ShotNotch(set, name("takvim-gun"), expanded: true);
        set.Vm.Dispose();

        RenderNotchAccessibilityScenes(name);

        // Raf: dolu ve boş. Kontrol: varsayılan sıra ve kayıtlı özel sıra.
        set = MakeNotch(music: false, shelfItems);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Shelf);
        ShotNotch(set, name("raf"), expanded: true);
        set.Vm.Dispose();

        set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Shelf);
        ShotNotch(set, name("raf-bos"), expanded: true);
        set.Vm.Dispose();

        set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.ControlCenter);
        Flush();
        ShotNotch(set, name("kontrol"), expanded: true);
        set.Vm.Dispose();

        // Parlaklık yolu yoksa kaydırıcı devre dışı ve neden yazılı.
        set = MakeNotch(music: false, brightnessSupported: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.ControlCenter);
        Flush();
        ShotNotch(set, name("kontrol-parlaklik-yok"), expanded: true);
        set.Vm.Dispose();

        // Kayıtlı özel döşeme sırası korunuyor mu
        set = MakeNotch(music: false, tileOrder: ["donotdisturb", "wifi", "bluetooth"]);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.ControlCenter);
        Flush();
        ShotNotch(set, name("kontrol-ozel-sira"), expanded: true);
        set.Vm.Dispose();

        RenderWirelessScenes(name);
    }

    // Bölünmüş döşeme (ok üstüne gelinmiş / basılmış), Wi-Fi ve Bluetooth listeleri, Ana kulaklık kartı.
    private static void RenderWirelessScenes(Func<string, string> name)
    {
        var set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.ControlCenter);
        Flush();
        ShotNotch(set, name("kontrol-bolunmus"), expanded: true);
        var wifiChevron =FindAll<System.Windows.Controls.Button>((System.Windows.DependencyObject)set.Window.Content)
            .First(b => System.Windows.Automation.AutomationProperties.GetName(b) == Koy.App.Resources.Strings.ControlOpenWifiList);
        ForceState(wifiChevron, "IsMouseOverPropertyKey", typeof(System.Windows.UIElement), true);
        ShotNotch(set, name("kontrol-ok-hover"), expanded: true);
        ForceState(wifiChevron, "IsPressedPropertyKey", typeof(System.Windows.Controls.Primitives.ButtonBase), true);
        ShotNotch(set, name("kontrol-ok-basili"), expanded: true);
        ForceState(wifiChevron, "IsPressedPropertyKey", typeof(System.Windows.Controls.Primitives.ButtonBase), false);
        ForceState(wifiChevron, "IsMouseOverPropertyKey", typeof(System.Windows.UIElement), false);
        set.Vm.Dispose();

        // Wi-Fi listesi: bağlı ağ üstte, kayıtlı / açık / güvenli ağlar, gizli ağ.
        set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.ControlCenter);
        set.Vm.ControlCenter.OpenPageCommand.Execute(Koy.Core.Radio.RadioKind.WiFi);
        Flush();
        ShotNotch(set, name("wifi-liste"), expanded: true);

        // Güvenli ve kayıtsız ağa tıklanınca satırın içinde şifre kutusu; bağlanıyor ve hata satırları.
        var rows = set.Vm.ControlCenter.Wifi.Rows;
        var secured = rows.First(r => r.Ssid == Sample.T("Komşu_5G", "Neighbor_5G"));
        set.Vm.ControlCenter.Wifi.ActivateCommand.Execute(secured);
        Flush();
        Settle();
        var box = FindAll<System.Windows.Controls.PasswordBox>((System.Windows.DependencyObject)set.Window.Content).FirstOrDefault(p => p.DataContext is Koy.App.Features.ControlCenter.WifiRowViewModel { IsPasswordOpen: true });
        if (box is not null)
            box.Password = "12345678";
        ShotNotch(set, name("wifi-sifre"), expanded: true);
        secured.IsPasswordOpen = false;
        rows.First(r => r.Ssid == Sample.T("Komşu_5G", "Neighbor_5G")).IsBusy = true;
        rows.First(r => r.Ssid == Sample.T("Kafe Misafir", "Cafe Guest")).ErrorText = Koy.App.Resources.Strings.Get("WifiErrTimeout");
        ShotNotch(set, name("wifi-baglaniyor-hata"), expanded: true);
        set.Vm.Dispose();

        // Konum izni yok: ağ adları gizli, açık mesaj ve konum ayarları bağlantısı.
        set = MakeNotch(music: false, locationBlocked: true);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.ControlCenter);
        set.Vm.ControlCenter.OpenPageCommand.Execute(Koy.Core.Radio.RadioKind.WiFi);
        Flush();
        ShotNotch(set, name("wifi-izin-yok"), expanded: true);
        set.Vm.Dispose();

        // Bluetooth listesi
        set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.ControlCenter);
        set.Vm.ControlCenter.OpenPageCommand.Execute(Koy.Core.Radio.RadioKind.Bluetooth);
        Flush();
        ShotNotch(set, name("bluetooth-liste"), expanded: true);
        set.Vm.Dispose();

        // Ana: kulaklık kartı (bağlı ses cihazı varken) ve kart yokken bugünkü düzen
        set = MakeNotch(music: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        Flush();
        ShotNotch(set, name("ana-kulaklik"), expanded: true);
        set.Vm.Dispose();

        set = MakeNotch(music: true, audioConnected: false);
        set.Vm.Controller.Expand(Koy.Core.Notch.NotchPanel.Home);
        Flush();
        ShotNotch(set, name("ana-kulaklik-yok"), expanded: true);
        set.Vm.Dispose();
    }

    private static IEnumerable<T> FindAll<T>(System.Windows.DependencyObject root) where T : System.Windows.DependencyObject
    {
        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                yield return match;
            foreach (var nested in FindAll<T>(child))
                yield return nested;
        }
    }

    // Çevrimdışı çizimde fare yok: hover / basılı hâli, salt okunur özelliğin anahtarıyla (yansıma) zorlanır.
    private static void ForceState(System.Windows.UIElement element, string keyName, Type owner, bool value)
    {
        var field = owner.GetField(keyName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        if (field?.GetValue(null) is System.Windows.DependencyPropertyKey key)
            element.SetValue(key, value);
        else
            Console.WriteLine($"uyarı: {keyName} bulunamadı, hover görüntüsü alınamaz");
    }
    /// <summary>Hakkında sayfası (kaldırma düğmesi kapalı ve açık) ve onay görünümü (ayarlar saklanır / silinir).</summary>
    private static void RenderUninstall(string outDir, string prefix, string theme)
    {
        var tempSettings = Path.Combine(Path.GetTempPath(), "koy-uisnap-" + Guid.NewGuid().ToString("N") + ".json");
        var store = new SettingsStore(tempSettings);
        store.Save(new AppSettings { General = new GeneralSettings { FirstRunCompleted = true }, Appearance = new AppearanceSettings { Material = Material } });

        try
        {
            var vm = new KoyWindowViewModel(store);
            var win = new KoyWindow(vm);
            if (win.FindName("ContentScrollViewer") is System.Windows.Controls.ScrollViewer sv)
                sv.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
            var root = (FrameworkElement)win.Content;
            root.Measure(new Size(880, double.PositiveInfinity));
            vm.SelectPage(8);

            string Path_(string name) => Path.Combine(outDir, $"{prefix}-{theme}-{name}.png");

            // Geliştirme çalıştırması: kurulu değil, düğme kapalı.
            RenderElement(root, 880, 680, Path_("hakkinda-devre-disi"));

            // Kurulu sürüm gibi: düğme açık. Gerçek kaldırıcıya hiçbir bağ yok, yalnız görünüm.
            vm.UninstallAvailability = Koy.Core.Uninstall.UninstallAvailability.Available;
            RenderElement(root, 880, 680, Path_("hakkinda"));

            vm.IsUninstallConfirming = true;
            RenderElement(root, 880, 680, Path_("onay"));

            vm.KeepSettingsOnUninstall = false;
            RenderElement(root, 880, 680, Path_("onay-ayarlar-silinecek"));

            vm.UninstallError = Koy.App.Resources.Strings.Get("UninstallFailed");
            RenderElement(root, 880, 680, Path_("onay-hata"));
        }
        finally
        {
            try { File.Delete(tempSettings); } catch { }
        }
    }

    /// <summary>Elemanı ölçer, yerleştirir ve nötr bir zemin üstüne PNG olarak yazar.</summary>
    private static void RenderElement(FrameworkElement el, double width, double minHeight, string path)
    {
        el.Measure(new Size(width, double.PositiveInfinity));
        var height = Math.Max(minHeight, Math.Ceiling(el.DesiredSize.Height));
        el.Measure(new Size(width, height));
        el.Arrange(new Rect(0, 0, width, height));
        el.UpdateLayout();

        const double pad = 16;
        var pxW = (int)Math.Ceiling((width + pad * 2) * Scale);
        var pxH = (int)Math.Ceiling((height + pad * 2) * Scale);

        var shot = new RenderTargetBitmap((int)Math.Ceiling(width * Scale), (int)Math.Ceiling(height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        shot.Render(el);

        // Köşeler saydam kalmasın diye orta gri zemin: hem koyu hem açık tema okunur.
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            if (!Transparent)
                dc.DrawRectangle(new SolidColorBrush(Backdrop), null, new Rect(0, 0, pxW, pxH));
            dc.DrawImage(shot, new Rect(pad * Scale, pad * Scale, shot.PixelWidth, shot.PixelHeight));
        }
        var final = new RenderTargetBitmap(pxW, pxH, 96, 96, PixelFormats.Pbgra32);
        final.Render(dv);

        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(final));
        using var fs = File.Create(path);
        enc.Save(fs);
        Console.WriteLine(path);
    }

    private static string? Arg(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
