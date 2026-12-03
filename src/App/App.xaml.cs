using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Koy.App.Features;
using Koy.App.Features.Actions;
using Koy.App.Features.Dock;
using Koy.App.Features.Menu;
using Koy.App.Features.Notch;
using Koy.App.Features.Settings;
using Koy.App.Features.Shortcuts;
using Koy.App.Features.Wizard;
using Koy.App.Resources;
using Koy.Core.Diagnostics;
using Koy.Core.Input;
using Koy.Core.Settings;
using Koy.Core.Shell;
using Koy.Core.Shortcuts;
using Koy.Core.Tray;
using Koy.Core.Updates;
using Koy.Platform.Media;
using Koy.Platform.Shell;
using Velopack;
using Velopack.Locators;

namespace Koy.App;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        StartupService.Configure(ResolveStartupExePath, IsVelopackInstalled);

        // Velopack kurulum ve güncelleme kancaları: kaldırma ve güncelleme sürecin ölmesiyle biter,
        // OnExit çalışmayabilir; görev çubuğu bu kancalarda mutlaka geri getirilir. Kaldırma kancası ayrıca
        // başlatma kaydını ve durum dosyalarını siler (30 sn sınırı, onay yok; ayarlara dokunmaz). (hata verse bile süreç düşmesin).
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => AppUninstaller.OnBeforeUninstallHook())
            .OnBeforeUpdateFastCallback(_ => App.SafeRestoreTaskbar())
            .OnAfterUpdateFastCallback(_ => App.SafeRestoreTaskbar())
            .Run();

        // Başka bir Koy çalışıyorsa onun Koy penceresi açılır, bu süreç hiçbir şeye dokunmadan çıkar.
        using var instance = SingleInstance.TryAcquire();
        if (instance is null)
            return;

        // Windows Run anahtarı çalışma dizinini System32 bırakır; AppContext.BaseDirectory ise Velopack'in
        // current\ klasörüdür — orada kalırsa dock'tan açılan uygulamalar CWD'yi miras alıp güncellemeyi kilitler.
        try
        {
            var workingDir = WorkingDirectoryPolicy.ResolveAppWorkingDirectory(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Directory.Exists);
            if (workingDir is not null)
                Environment.CurrentDirectory = workingDir;
        }
        catch
        {
        }

        var app = new App();
        app.InitializeComponent();
        instance.ListenForActivation(() =>
            app.Dispatcher.BeginInvoke(() => KoyWindow.ShowInstance()));
        app.Run();
    }

    internal static bool IsVelopackInstalled()
    {
        try
        {
            var locator = VelopackLocator.Current;
            return locator.CurrentlyInstalledVersion is not null && !locator.IsPortable;
        }
        catch
        {
            return false;
        }
    }

    internal static string? ResolveStartupExePath()
    {
        try
        {
            var locator = VelopackLocator.Current;
            return StartupPathPolicy.ResolveTargetPath(
                isInstalled: locator.CurrentlyInstalledVersion is not null,
                isPortable: locator.IsPortable,
                rootAppDir: locator.RootAppDir,
                processPath: Environment.ProcessPath,
                fileExists: File.Exists);
        }
        catch
        {
            return Environment.ProcessPath;
        }
    }
}

public partial class App : Application, IDisposable
{
    private readonly List<IFeature> _features = [];
    private bool _disposed;
    private TrayIconManager? _trayIconManager;
    private ShortcutController? _shortcuts;
    private HotCornerController? _hotCorners;
    private ConsoleCloseGuard? _consoleCloseGuard;
    private readonly SharedServices _services = new();

    private static readonly TimeSpan PauseDuration = TimeSpan.FromHours(1);
    private static readonly TimeSpan ExplorerWaitInterval = TimeSpan.FromMilliseconds(500);
    private const int MaxExplorerWaitAttempts = 30;
    private DispatcherTimer? _pauseTimer;
    private DispatcherTimer? _explorerWaitTimer;
    private int _explorerWaitAttempts;

    /// <summary>Genel kısayollar; Kısayollar sayfası kayıt sonuçlarını buradan okur.</summary>
    public ShortcutController? Shortcuts => _shortcuts;

    /// <summary>"1 saat duraklat" etkin mi: çentik ve dock kapalı, Windows görev çubuğu geri gelmiş durumda.</summary>
    public bool IsPaused { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Bellek: GPU ile çizimde sürücü sürece ~135 MB ekliyor (ölçüm: 169 MB → 34 MB private, RTX 4050).
        // Yüzeyler küçük olduğu için yazılımla çizim yeterli. Karşılaştırma için KOY_GPU=1.
        if (Environment.GetEnvironmentVariable("KOY_GPU") != "1")
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

        // Görev çubuğu güvenliği: önceki oturum çöktüyse görev çubuğunu geri getir.
        SafeRestoreTaskbar();
        InstallGlobalErrorHandlers();

        // Oturum kapanırken Gezgin, OnExit'ten önce gidebilir: görev çubuğu Gezgin hâlâ canlıyken geri getirilir
        // (AUTOHIDE bir sonraki oturuma kalmasın). Dock'un yeniden gizlemesi kısa süre bastırılır.
        SessionEnding += (_, _) =>
        {
            TaskbarService.BeginShutdown();
            // Durum dosyası korunur (BeginShutdown'dan sonra Restore bunu kendisi yapar): kapanan Gezgin AUTOHIDE'ı
            // kalıcı yazmazsa sonraki oturumun geri yüklemesi yine bilir.
            SafeCloseTrayHost();
            SafeRestoreTaskbar();
        };
        StartupService.ReconcileInstalled();

        var store = new SettingsStore(SettingsStore.DefaultPath);
        var settings = store.Load();

        // Tema ve ortak kaynaklar, ilk pencere (sihirbaz dahil) oluşmadan önce yüklenir.
        ThemeManager.Apply(this, settings);

        // İlk açılış sihirbazı: Ayar henüz tamamlanmadıysa 3 adımlı sihirbazı başlat
        bool isFirstRun = !settings.General.FirstRunCompleted;
        if (isFirstRun)
        {
            var wizard = new SetupWizardWindow();
            wizard.ShowDialog();
            settings = store.Load();
        }

        // Sihirbaz X ile kapatıldıysa (tamamlanmadıysa) dock açılıp görev çubuğu gizlenmesin.
        settings = FirstRunPolicy.ApplySafeDefaultsIfIncomplete(settings);

        var culture = new System.Globalization.CultureInfo(settings.General.Language == "en" ? "en-US" : "tr-TR");
        System.Globalization.CultureInfo.CurrentUICulture = culture;
        System.Globalization.CultureInfo.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;

        // Dock Koy logosu tıklandığında Sağ Alt Menüyü aç
        DockViewModel.OpenKoyMenuHandler = () => SagAltMenuWindow.Toggle();

        // Sistem tepsisi simgesi: dock kapalıyken de Koy menüsüne erişilmesini sağlar
        _trayIconManager = new TrayIconManager();
        _trayIconManager.ExplorerRestarted += OnExplorerRestarted;
        // Dock açılacaksa Koy simgesi dock'un sağ ucunda olacağı için bildirim alanı simgesi hiç eklenmez
        // (dock hiç pencere açamazsa özellikler başlayınca RefreshNotificationAreaIcon simgeyi geri getirir).
        _trayIconManager.Start(showIcon: !settings.Dock.Enabled);

        // Yalnız açık özellikler başlatılır. Dock kapalıyken görev çubuğuna hiç dokunulmaz.
        if (settings.Notch.Enabled)
            _features.Add(new NotchFeature(settings, _services));

        if (settings.Dock.Enabled)
            _features.Add(CreateDockFeature(settings));

        // Bir özelliğin açılış hatası diğerlerini ve sonraki adımları (kısayollar, kurallar, güncelleme) durdurmaz;
        // yarım kurulan özellik geri alınır (Stop görev çubuğunu da geri getirir).
        foreach (var feature in _features.ToArray())
        {
            try
            {
                feature.Start();
            }
            catch (Exception ex)
            {
                CrashLog.Write($"{feature.GetType().Name}.Start", ex);
                CrashLog.Guard($"{feature.GetType().Name}.Stop (açılış hatası sonrası)", feature.Stop);
                _features.Remove(feature);
            }
        }

        // Oturum açılışında Explorer görev çubuğu henüz kurulmamışsa hazır olana kadar sınırlı süre beklenir.
        if (!TaskbarService.IsExplorerTaskbarReady)
            StartExplorerWaitTimer();

        // Bağlam kuralları: etkin kural yoksa hiçbir şeye abone olmaz.
        Koy.App.Features.Rules.ContextRuleService.Instance.Start(_services);

        // Güncellemeleri otomatik denetle: açılıştan sonra, uykudan dönüşte ve kilit açılınca (son denetim eskimişse).
        _ = AutoUpdater.StartAsync();

        // Genel kısayollar: çentik/dock açık olmasa da çalışır.
        _shortcuts = new ShortcutController();
        _shortcuts.Triggered += OnShortcutTriggered;
        _shortcuts.Start(settings);

        // Ekran köşeleri: hiçbir köşeye eylem bağlı değilse (varsayılan) zamanlayıcı hiç kurulmaz.
        _hotCorners = new HotCornerController(RunInputAction);
        _hotCorners.Apply(settings.HotCorners);

        // İlk kurulumdan hemen sonra ana uygulama doğrudan ekrana çıksın
        if (isFirstRun)
        {
            KoyWindow.ShowInstance();
        }
        else if (UpdateFlowPolicy.ShouldShowWhatsNew(AppInfo.Version, settings.General.LastSeenVersion, settings.General.FirstRunCompleted))
        {
            KoyWindow.ShowInstance();
            KoyWindow.Instance.ViewModel.OpenWhatsNewOverlay();
        }
    }

    private DockFeature CreateDockFeature(AppSettings settings)
    {
        var dock = new DockFeature(settings, _services);
        dock.WindowCountChanged += () => CrashLog.Guard("Bildirim alanı simgesi", RefreshNotificationAreaIcon);
        dock.OpenNotchMusicRequested += () => CrashLog.Guard("Çentik müzik aç", () => _features.OfType<NotchFeature>().FirstOrDefault()?.OpenMusic());
        return dock;
    }

    /// <summary>
    /// Koy'un bildirim alanı simgesi yalnız dock penceresi yokken görünür (dock'ta Koy düğmesi var; iki simge olmasın).
    /// Dock kapanınca, duraklatılınca ya da hiçbir ekranda dock açılmayınca simge geri gelir.
    /// </summary>
    private void RefreshNotificationAreaIcon()
    {
        var dockWindows = _features.OfType<DockFeature>().Sum(d => d.WindowCount);
        _trayIconManager?.SetIconVisible(TrayHostPolicy.ShouldShowNotificationAreaIcon(dockWindows));
    }

    /// <summary>Kısayol ayarı değişti: diskteki ayarlarla yeniden kaydeder.</summary>
    public void ApplyShortcuts()
    {
        _shortcuts?.Apply(new SettingsStore(SettingsStore.DefaultPath).Load());
    }

    /// <summary>Köşe ayarı değişti: diskteki ayarlarla köşe takibini açar, kapatır ya da günceller.</summary>
    public void ApplyHotCorners()
    {
        _hotCorners?.Apply(new SettingsStore(SettingsStore.DefaultPath).Load().HotCorners);
    }

    /// <summary>
    /// Kısayol dışı tetikleyicilerin (ekran köşeleri) ortak eylem dağıtıcısı. Yalnız Koy'un var olan yeteneklerine bağlanır;
    /// burada karşılığı olmayan eylem sessizce yok sayılır.
    /// </summary>
    private void RunInputAction(InputAction action)
    {
        switch (action)
        {
            case InputAction.OpenNotch:
                OnShortcutTriggered(ShortcutAction.ToggleNotch);
                break;
            case InputAction.OpenSearch:
                OnShortcutTriggered(ShortcutAction.OpenSearch);
                break;
            case InputAction.OpenKoyWindow:
                OnShortcutTriggered(ShortcutAction.OpenKoyWindow);
                break;
            case InputAction.ToggleDock:
                OnShortcutTriggered(ShortcutAction.ToggleDock);
                break;
        }
    }

    private void OnShortcutTriggered(ShortcutAction action)
    {
        switch (action)
        {
            case ShortcutAction.OpenKoyWindow:
                KoyWindow.ShowInstance();
                break;
            case ShortcutAction.ToggleNotch:
                _features.OfType<NotchFeature>().FirstOrDefault()?.ToggleExpanded();
                break;
            case ShortcutAction.OpenShelf:
                _features.OfType<NotchFeature>().FirstOrDefault()?.OpenShelf();
                break;
            case ShortcutAction.ToggleDock:
                ToggleDockEnabled();
                break;
            case ShortcutAction.OpenMenu:
                SagAltMenuWindow.Toggle();
                break;
            case ShortcutAction.PlayPause:
                _ = PlayPauseAsync();
                break;
            case ShortcutAction.OpenSearch:
                _features.OfType<NotchFeature>().FirstOrDefault()?.ToggleSearch();
                break;
            case ShortcutAction.OpenSearchClipboard:
                _features.OfType<NotchFeature>().FirstOrDefault()?.ToggleSearch(useClipboard: true);
                break;
            case ShortcutAction.ColorPicker:
                Koy.App.Features.ColorPicker.ColorPickerController.Toggle();
                break;
            case ShortcutAction.VoiceCommand:
                _features.OfType<NotchFeature>().FirstOrDefault()?.ToggleVoiceCommand();
                break;
        }
    }

    /// <summary>Dock'u göster/gizle: sağ alt menüdeki anahtarla aynı etki (ayar da kaydedilir).</summary>
    private void ToggleDockEnabled()
    {
        var store = new SettingsStore(SettingsStore.DefaultPath);
        var current = store.Load();
        UpdateDockState(!current.Dock.Enabled);
    }

    private async Task PlayPauseAsync()
    {
        try
        {
            if (_services.RunningMediaService is { } running)
            {
                await running.PlayPauseAsync();
                return;
            }

            // Çentik ve dock kapalı: servisi yalnız bu iş için kur, sonra bırak (AGENTS.md #5).
            using var temporary = new MediaService();
            await temporary.StartAsync();
            await temporary.PlayPauseAsync();
        }
        catch (Exception ex)
        {
            CrashLog.Write("Kısayol: oynat/duraklat", ex);
        }
    }

    private void StartExplorerWaitTimer()
    {
        _explorerWaitAttempts = 0;
        _explorerWaitTimer ??= new DispatcherTimer(DispatcherPriority.Background) { Interval = ExplorerWaitInterval };
        _explorerWaitTimer.Tick -= OnExplorerWaitTick;
        _explorerWaitTimer.Tick += OnExplorerWaitTick;
        _explorerWaitTimer.Stop();
        _explorerWaitTimer.Start();
    }

    private void StopExplorerWaitTimer()
    {
        if (_explorerWaitTimer is null)
            return;

        _explorerWaitTimer.Stop();
        _explorerWaitTimer.Tick -= OnExplorerWaitTick;
        _explorerWaitTimer = null;
    }

    private void OnExplorerWaitTick(object? sender, EventArgs e)
    {
        if (TaskbarService.IsExplorerTaskbarReady)
        {
            StopExplorerWaitTimer();
            OnExplorerRestarted();
            return;
        }

        if (++_explorerWaitAttempts >= MaxExplorerWaitAttempts)
            StopExplorerWaitTimer();
    }

    /// <summary>
    /// Explorer (yeniden) başladığında dock gizlemesini ve AppBar'ı yeniden uygular; dock kapalıyken önceki oturumdan
    /// kalma görev çubuğu durumu varsa yalnız onu geri yükler (AGENTS.md #12).
    /// </summary>
    private void OnExplorerRestarted()
    {
        StopExplorerWaitTimer();
        CrashLog.Guard("Explorer yeniden başladı", () =>
        {
            var docks = _features.OfType<DockFeature>().ToList();
            if (docks.Count > 0)
            {
                foreach (var dock in docks)
                    dock.ReapplyTaskbarHiding();
            }
            else if (TaskbarService.HasPendingRestore)
            {
                SafeRestoreTaskbar();
            }

            RefreshNotificationAreaIcon();
        });
    }

    internal static void SafeRestoreTaskbar()
    {
        try
        {
            TaskbarService.Restore();
        }
        catch (Exception ex)
        {
            CrashLog.Write("TaskbarService.Restore başarısız", ex);
        }
    }

    /// <summary>
    /// Çökme işleyicilerinde Koy'un tepsi penceresini beklemeden kapatır: görev çubuğu geri geldiği için Windows
    /// tepsisi hemen asıl sahibine döner (süreç yaşamaya devam ediyorsa da). Hata verse bile akışı bozmaz.
    /// </summary>
    private void SafeCloseTrayHost()
    {
        try
        {
            _services.RequestTrayHostClose();
        }
        catch (Exception ex)
        {
            CrashLog.Write("Tepsi penceresi kapatılamadı", ex);
        }
    }

    private void InstallGlobalErrorHandlers()
    {
        // Önce log, sonra görev çubuğu: Restore bir istisna atsa bile kayıt yazılmış olur.
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            CrashLog.Write(args.IsTerminating ? "AppDomain Unhandled (süreç sonlanıyor)" : "AppDomain Unhandled", args.ExceptionObject);
            TaskbarService.BeginAppExit();
            SafeCloseTrayHost();
            SafeRestoreTaskbar();
        };

        // Arayüz iş parçacığı hatasında Koy açık kalır (tek bozuk olay işleyicisi kullanıcının ayarlarını ve
        // görev çubuğunu götürmesin). Ölümcül sınıf ve aynı hatanın hızla tekrarı (kısır döngü) kapanmaya bırakılır.
        var uiPolicy = new UiExceptionPolicy();
        DispatcherUnhandledException += (_, args) =>
        {
            CrashLog.Write("Dispatcher Unhandled", args.Exception);
            // Koy açık kalacaksa görev çubuğuna dokunulmaz: Restore gözcüyü durdurur ve çubuğu gösterir, dock ise
            // çalışmaya devam ederdi (çift çubuk, gözcüsüz dock). Geri getirme yalnız süreç gerçekten kapanırken.
            if (uiPolicy.ShouldHandle(args.Exception, DateTime.UtcNow))
            {
                args.Handled = true;
                return;
            }
            TaskbarService.BeginAppExit();
            SafeCloseTrayHost();
            SafeRestoreTaskbar();
        };

        // Gözlenmeyen Task hataları: süreci düşürmez, ama izi kalsın.
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            CrashLog.Write("Unobserved Task", args.Exception);
            args.SetObserved();
        };

        // Süreç WPF OnExit'e uğramadan kapanırsa (Ctrl+C, terminal kapatma, harici sinyal) görev çubuğu geri gelsin.
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            TaskbarService.BeginAppExit();
            SafeCloseTrayHost();
            SafeRestoreTaskbar();
        };

        Console.CancelKeyPress += (_, args) =>
        {
            args.Cancel = true;
            TaskbarService.BeginAppExit();
            if (!Dispatcher.HasShutdownStarted)
            {
                Dispatcher.BeginInvoke(() => Shutdown());
            }
            else
            {
                SafeCloseTrayHost();
                SafeRestoreTaskbar();
            }
        };

        _consoleCloseGuard = new ConsoleCloseGuard(isSessionEnding =>
        {
            if (isSessionEnding)
                TaskbarService.BeginShutdown();
            else
                TaskbarService.BeginAppExit();
            SafeCloseTrayHost();
            SafeRestoreTaskbar();
        });
    }

    /// <summary>
    /// Uygulamayı temiz kapatır: önce yeni görev çubuğu gizlemeleri kesilir, ardından WPF <see cref="Application.Shutdown()"/>
    /// ile <see cref="OnExit"/> dock'u/tepsiyi durdurup görev çubuğunu kesin geri yükler.
    /// </summary>
    public static void RequestExit()
    {
        TaskbarService.BeginAppExit();
        Current?.Shutdown();
    }

    public void UpdateNotchState(bool enabled)
    {
        if (IsPaused)
            return;

        var store = new SettingsStore(SettingsStore.DefaultPath);
        var current = store.Load();
        if (current.Notch.Enabled != enabled)
            store.Save(current with { Notch = current.Notch with { Enabled = enabled } });

        if (KoyWindow.IsCreated)
            KoyWindow.SyncFeatureStates(notchEnabled: enabled);

        if (SagAltMenuWindow.IsCreated)
            SagAltMenuWindow.SyncFeatureStates(notchEnabled: enabled);

        var existingNotch = _features.OfType<NotchFeature>().FirstOrDefault();
        if (enabled && existingNotch is null)
        {
            var settings = store.Load();
            var notch = new NotchFeature(settings, _services);
            _features.Add(notch);
            notch.Start();
        }
        else if (!enabled && existingNotch is not null)
        {
            existingNotch.Stop();
            _features.Remove(existingNotch);
        }
    }

    /// <summary>Görev çubuğu elle geri getirildi: çalışan dock Koy'un tepsi penceresini bırakır.</summary>
    public void NotifyTaskbarRestoredManually()
    {
        foreach (var dock in _features.OfType<DockFeature>())
            dock.OnTaskbarRestoredManually();
    }

    public void UpdateDockState(bool enabled)
    {
        if (IsPaused)
            return;

        var store = new SettingsStore(SettingsStore.DefaultPath);
        var current = store.Load();
        if (current.Dock.Enabled != enabled)
            store.Save(current with { Dock = current.Dock with { Enabled = enabled } });

        if (KoyWindow.IsCreated)
            KoyWindow.SyncFeatureStates(dockEnabled: enabled);

        if (SagAltMenuWindow.IsCreated)
            SagAltMenuWindow.SyncFeatureStates(dockEnabled: enabled);

        var existingDock = _features.OfType<DockFeature>().FirstOrDefault();
        if (enabled && existingDock is null)
        {
            var settings = store.Load();
            var dock = CreateDockFeature(settings);
            _features.Add(dock);
            dock.Start();
        }
        else if (!enabled && existingDock is not null)
        {
            existingDock.Stop();
            _features.Remove(existingDock);
            TaskbarService.Restore();
        }
    }

    /// <summary>
    /// Ayarlar değişince dock'u günceller. Çalışan dock yerinde güncellenir (görev çubuğu ve çalışma alanı oynamaz);
    /// yalnız dock yoksa kurulur. Dock'u gerçekten kapatan yol <see cref="UpdateDockState"/>'tir.
    /// </summary>
    public void ReloadDock()
    {
        if (IsPaused)
            return;

        var existingDock = _features.OfType<DockFeature>().FirstOrDefault();
        var settings = new SettingsStore(SettingsStore.DefaultPath).Load();
        if (existingDock is not null && settings.Dock.Enabled)
        {
            existingDock.ApplySettings(settings);
            return;
        }

        if (existingDock is not null)
        {
            existingDock.Stop();
            _features.Remove(existingDock);
        }

        if (settings.Dock.Enabled)
        {
            var dock = CreateDockFeature(settings);
            _features.Add(dock);
            dock.Start();
        }
    }

    /// <summary>Çalışan çentiği durdurur, ayarlar açıksa yeni ayarlarla yeniden başlatır.</summary>
    public void ReloadNotch()
    {
        if (IsPaused)
            return;

        // Görünümden bağımsız durum (Pomodoro, sayaç, kronometre, uyanık tut, pano geçmişi) yeni örneğe devredilir.
        NotchCarryOver? carry = null;
        var existingNotch = _features.OfType<NotchFeature>().FirstOrDefault();
        if (existingNotch is not null)
        {
            carry = existingNotch.StopForReload();
            _features.Remove(existingNotch);
        }

        try
        {
            var settings = new SettingsStore(SettingsStore.DefaultPath).Load();
            if (settings.Notch.Enabled)
            {
                var notch = new NotchFeature(settings, _services, carry);
                _features.Add(notch);
                notch.Start();
            }
        }
        finally
        {
            carry?.ReleaseUnclaimed(_services);
        }
    }

    /// <summary>
    /// Duraklat: çentik ve dock durdurulur (dock Stop ile görev çubuğunu geri getirir), tepsi simgesi kalır.
    /// Bir saat sonra ya da tekrar basılınca özellikler diskteki ayarlara göre yeniden başlar.
    /// Ayar dosyasına dokunulmaz; duraklatma yalnız bu oturum için geçerlidir.
    /// </summary>
    public void SetPaused(bool paused)
    {
        if (IsPaused == paused)
            return;

        if (paused)
        {
            foreach (var feature in _features)
                feature.Stop();
            _features.Clear();
            SafeRestoreTaskbar();

            IsPaused = true;
            _pauseTimer ??= new DispatcherTimer { Interval = PauseDuration };
            _pauseTimer.Tick -= OnPauseTimerTick;
            _pauseTimer.Tick += OnPauseTimerTick;
            _pauseTimer.Stop();
            _pauseTimer.Start();
        }
        else
        {
            IsPaused = false;
            _pauseTimer?.Stop();
            ReloadAllFeatures();
        }
    }

    private void OnPauseTimerTick(object? sender, EventArgs e)
    {
        CrashLog.Guard("Duraklatma sona erdi", () => SetPaused(false));
    }

    /// <summary>Ayarlar sıfırlandığında iki özelliği de diskteki ayarlara göre yeniden kurar.</summary>
    public void ReloadAllFeatures()
    {
        ReloadNotch();
        ReloadDock();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        TaskbarService.BeginAppExit();
        _consoleCloseGuard?.Dispose();
        _consoleCloseGuard = null;
        AutoUpdater.Stop();
        // Sıra önemli: özellikler servisleri hâlâ kullanırken servisler atılmamalı.
        Dispose();

        TaskbarService.Restore();
        AppUninstaller.CleanAfterExit();
        UpdateClient.ApplyPendingOnExit();
        base.OnExit(e);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        StopExplorerWaitTimer();
        _pauseTimer?.Stop();
        _pauseTimer = null;

        _shortcuts?.Dispose();
        _shortcuts = null;

        _hotCorners?.Dispose();
        _hotCorners = null;

        _trayIconManager?.Dispose();
        _trayIconManager = null;

        Koy.App.Features.Rules.ContextRuleService.Instance.Stop();

        foreach (var feature in _features)
            feature.Stop();

        _services.Dispose();
        GC.SuppressFinalize(this);
    }
}
