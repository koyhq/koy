using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Koy.App.Features.Calendar;
using Koy.App.Features.ClipboardPanel;
using Koy.App.Features.ControlCenter;
using Koy.App.Features.Focus;
using Koy.App.Features.Home;
using Koy.App.Features.Notch.LiveBackground;
using Koy.App.Features.Music;
using Koy.App.Features.Notch.OSD;
using Koy.App.Features.Search;
using Koy.App.Resources;
using Koy.App.Features.Settings;
using Koy.App.Features.Shelf;
using Koy.App.Features.Status;
using Koy.App.Features.SystemInfo;
using Koy.Core.Clock;
using Koy.Core.Notch;
using Koy.Core.Power;
using Koy.Core.Settings;
using Koy.Core.Visibility;

namespace Koy.App.Features.Notch;

public sealed partial class NotchViewModel : ObservableObject, IDisposable
{
    private readonly NotchController _controller;
    private readonly MusicViewModel _music;
    private readonly ControlCenterViewModel _controlCenter;
    private readonly StatusViewModel _status;
    private readonly FocusViewModel _focus;
    private readonly ShelfViewModel _shelf;
    private readonly CalendarViewModel _calendar;
    private readonly ClipboardViewModel? _clipboard;
    private readonly VisibilityController _visibility;
    private readonly Dispatcher _dispatcher;
    private DispatcherTimer? _clockTimer;
    private SearchViewModel? _search;
    private nint _windowBeforeSearch;
    private bool _disposed;

    public AppSettings Settings { get; }
    public NotchController Controller => _controller;
    public MusicViewModel Music => _music;
    public ControlCenterViewModel ControlCenter => _controlCenter;
    public StatusViewModel Status => _status;
    public FocusViewModel Focus => _focus;
    public ShelfViewModel Shelf => _shelf;
    public CalendarViewModel Calendar => _calendar;

    /// <summary>Arama paneli; ilk açılışta kurulur, açılmadıysa null.</summary>
    public SearchViewModel? Search => _search;

    /// <summary>Arama açık: durum satırı, sayfa ve sekmeler gizlidir.</summary>
    public bool IsSearchOpen => _search?.IsOpen == true;

    /// <summary>Arama kapandı; değer odağın döneceği pencere (yoksa 0).</summary>
    public event Action<nint>? SearchClosed;

    /// <summary>Pano sayfası; pano geçmişi ayarı kapalıysa null (sekme de yoktur).</summary>
    public ClipboardViewModel? Clipboard => _clipboard;

    /// <summary>Sistem sayfası ve Ana'daki kartlar aynı örneği paylaşır.</summary>
    public SystemStatsViewModel SystemStats => Home.Stats;

    /// <summary>Ana sayfanın verisi (müzik ya da selamlama, hava, çalışan zamanlayıcı, bildirim komutu).</summary>
    public HomeViewModel Home { get; }
    public VisibilityController Visibility => _visibility;
    public OsdIndicatorViewModel Osd { get; }

    /// <summary>Boşta saat gösterilsin mi (ayar: Saat ve pil / Yalnız saat / Hiçbiri).</summary>
    public bool ShowIdleClock => IdleDisplay.ShowClock(Settings.Notch.IdleDisplay);

    /// <summary>
    /// Boşta pil gösterilsin mi (ayar izin veriyorsa ve bilgisayarda pil varsa). Bir zamanlayıcı çalışırken pilin yerine
    /// kalan süre yazılır.
    /// </summary>
    public bool ShowIdleBattery => HasBattery && IdleDisplay.ShowBattery(Settings.Notch.IdleDisplay)
        && !IdleDisplay.IsRing(Settings.Notch.IdleDisplay) && !_focus.HasRunning;

    /// <summary>Boşta görünüm "halka pil ve gün/saat" mi. Ayar değişince çentik yeniden kurulduğundan ömür boyu sabittir.</summary>
    public bool IsIdleRing => IdleDisplay.IsRing(Settings.Notch.IdleDisplay);

    /// <summary>Klasik yerleşimde soldaki saat (halka modunda saat sağda, gün adıyla birlikte).</summary>
    public bool ShowIdleClassicClock => ShowIdleClock && !IsIdleRing;

    /// <summary>Halka modunda soldaki pil halkası ve yüzde. Pilsiz kasada ve zamanlayıcı çalışırken gizli.</summary>
    public bool ShowIdleRing => HasBattery && IsIdleRing && !_focus.HasRunning;

    /// <summary>Halka modunda Peek'te saatin yanındaki kısa tarih ("· 18 Kas").</summary>
    public bool ShowIdlePeekDate => IsIdleRing
        && NotchLayout.ShowPeekDetails(State, Music.HasTrack)
        && IdleDisplay.ShowPeekDetails(Settings.Notch.IdleDisplay);

    /// <summary>Halkanın dolu kısmı; yalnız pil yüzdesi değişince yeniden kurulur (dondurulmuş, zamanlayıcı yok).</summary>
    [ObservableProperty]
    private Geometry? _batteryRingGeometry;

    /// <summary>Halka rengi: normalde yeşil, düşükte uyarı, kritikte kırmızı (Core: <see cref="BatteryTone"/>).</summary>
    [ObservableProperty]
    private Brush _batteryRingBrush = RingNormalBrush;

    /// <summary>Halkanın yanındaki yüzde ("43%", Windows tepsisi gibi).</summary>
    [ObservableProperty]
    private string _batteryPercentText = "";

    /// <summary>Halkanın yanındaki küçük işaret (yıldırım, fiş, yaprak); yoksa null.</summary>
    [ObservableProperty]
    private Geometry? _batteryMark;

    /// <summary>Halka modunda sağdaki gün ve saat ("Sal 19:21").</summary>
    [ObservableProperty]
    private string _idleDayTime = "";

    /// <summary>Halka modunda Peek'teki kısa tarih ("· 18 Kas").</summary>
    [ObservableProperty]
    private string _idlePeekDate = "";

    private static readonly Brush RingNormalBrush = Frozen(0x4A, 0xDE, 0x80);
    private static readonly Brush RingWarningBrush = Frozen(0xFB, 0xBF, 0x24);
    private static readonly Brush RingLowBrush = Frozen(0xFB, 0x71, 0x85);

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private CultureInfo IdleCulture => new(Settings.General.Language == AppLanguage.English ? "en-US" : "tr-TR");

    /// <summary>Kapalı çentikte pil / Wi-Fi / Bluetooth yerine zamanlayıcının süresi görünsün mü.</summary>
    public bool ShowIdleTimer => _focus.HasRunning;

    /// <summary>Kapalı çentikteki süre ("18:24"); saniyede bir yalnız zamanlayıcı çalışırken değişir.</summary>
    public string IdleTimerText => _focus.RunningText;

    /// <summary>Pil tasarrufu: pille çalışırken çentik animasyonsuz (anında) geçer.</summary>
    /// <summary>Çentik biçimi yüzen ada mı. Ayar değişince çentik yeniden kurulduğundan ömür boyu sabittir.</summary>
    public bool IsFloating => NotchStyle.IsFloating(EffectiveStyle);

    /// <summary>0.3 Grafit Ada görünümü (önizleme bayrağı). Ayar değişince çentik yeniden kurulur; ömür boyu sabittir.</summary>
    public bool IsGraphite => Settings.Notch.GraphiteDesign;

    // Grafit açıkken biçim her zaman yüzen ada.
    private NotchStyleMode EffectiveStyle => NotchGraphite.EffectiveStyle(Settings.Notch.Style, IsGraphite);

    /// <summary>Üst köşe kulağı: yapışıkta 12, yüzen adada 0 (kulaksız, bütün hâllerde).</summary>
    public double EarRadius => NotchStyle.EarRadius(EffectiveStyle);

    /// <summary>Pencerenin ekran üstünden uzaklığı (DIP): yapışıkta 0, yüzen adada 9, Grafit'te 10. Tuval boyutu değişmez (AGENTS #13).</summary>
    public double TopOffsetDip => NotchGraphite.TopOffset(Settings.Notch.Style, IsGraphite);

    public bool ReduceMotion => Settings.Appearance.BatterySaverReduceMotion && _status.IsOnBattery;

    /// <summary>Canlı arka plan (issue #67): açık çentik zemini ve müzik kartı zemini için seçim ve oynatma kararı. Varsayılan kapalı.</summary>
    public LiveBackgroundState LiveBackground { get; }

    /// <summary>"Geri al" şeridi: Pano/Raf temizleme, etkinlik ve görev silme onaysız olur, birkaç saniye geri alınabilir.</summary>
    public UndoToastViewModel Undo { get; }

    /// <summary>Müzik çalarken dalga simgesi gösterilsin mi.</summary>
    public bool ShowMusicWaveform => Settings.Music.ShowWaveform;

    /// <summary>
    /// Dalga simgesinin rengi: "Albüm kapağı" seçiliyse kapak rengi, "Tema vurgusu"nda kullanıcının vurgu rengi (KoyAccent).
    /// Eskiden var olmayan bir kaynağa bakıyordu ve vurgu seçimi hiç uygulanmıyordu (hep sabit yeşil).
    /// </summary>
    public Brush WaveformBrush => (Settings.Music.VisualizerColorSource == NotchVisualizerColorSource.Artwork && _music.SpectrumBrush is not null)
        ? _music.SpectrumBrush
        : (Brush?)System.Windows.Application.Current?.TryFindResource("KoyAccent") ?? new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));

    /// <summary>Açık çentiğin üstündeki sekmeler; ayarlarda açık paneller, ayardaki sırayla.</summary>
    public ObservableCollection<NotchTabViewModel> Tabs { get; } = [];

    /// <summary>Üst satırın sağındaki sekmeler: Ana dışındaki açık paneller (Ana ve Müzik ortadaki anahtarda).</summary>
    public ObservableCollection<NotchTabViewModel> SideTabs { get; } = [];

    /// <summary>Ortadaki anahtarda Müzik seçili (Ana sekmesi ve müzik yüzü).</summary>
    public bool IsMusicPageSelected => CurrentPanel == NotchPanel.Home && Home.IsMusicPage;

    /// <summary>Ortadaki anahtarda Ana seçili.</summary>
    public bool IsHomePageSelected => CurrentPanel == NotchPanel.Home && Home.IsHomePage;

    /// <summary>Sekme çubuğu görünür mü (biçim "gizli" değilse; issue #78). Gizliyken paneller tekerlek ve kısayolla değişir.</summary>
    public bool ShowTabBar => Settings.Notch.TabBarStyle != NotchTabBarStyle.Hidden;

    /// <summary>Sekme adları görünür mü (biçim "simge ve ad").</summary>

    /// <summary>Kontrol paneli açıksa Wi-Fi / Bluetooth izlenir ve kapalı çentikte simgeleri gösterilebilir.</summary>
    public bool ShowRadioStatus { get; }

    /// <summary>Boşta Wi-Fi / Bluetooth simgeleri gösterilsin mi (Kontrol paneli açık ve boşta görünüm "saat, pil ve bağlantılar").</summary>
    public bool ShowIdleRadio => ShowRadioStatus && !_focus.HasRunning
        && (IdleDisplay.ShowRadioWhenCollapsed(Settings.Notch.IdleDisplay)
            || (IdleDisplay.ShowRadio(Settings.Notch.IdleDisplay) && NotchLayout.ShowPeekDetails(State, Music.HasTrack)));

    /// <summary>"Çentiği açık tut" açık: fare çıkınca kapanmaz.</summary>
    public bool IsPinned => _controller.IsPinned;

    /// <summary>İğnenin durumu ekran okuyucuya: açık ("Açık") ya da kapalı ("Kapalı").</summary>
    public string PinStatus => Strings.Get(IsPinned ? "On" : "Off");

    // --- GİZLİLİK GÖSTERGESİ (KAMERA / MİKROFON) ---
    [ObservableProperty]
    private bool _isCameraActive;

    [ObservableProperty]
    private bool _isMicrophoneActive;

    [ObservableProperty]
    private string _privacyToolTip = "";

    public bool HasPrivacyActivity => IsCameraActive || IsMicrophoneActive;

    public void UpdatePrivacyState(Koy.Core.Privacy.PrivacyState state)
    {
        if (!Settings.Notch.ShowPrivacyIndicator)
        {
            IsCameraActive = false;
            IsMicrophoneActive = false;
            PrivacyToolTip = string.Empty;
            OnPropertyChanged(nameof(HasPrivacyActivity));
            return;
        }

        IsCameraActive = state.IsCameraInUse;
        IsMicrophoneActive = state.IsMicrophoneInUse;
        PrivacyToolTip = Koy.Core.Privacy.CaptureUsagePolicy.FormatToolTip(
            state,
            Strings.Get("PrivacyTooltipCamAndMic"),
            Strings.Get("PrivacyTooltipCam"),
            Strings.Get("PrivacyTooltipMic"),
            Strings.Get("PrivacyUnknownApp"));
        OnPropertyChanged(nameof(HasPrivacyActivity));
    }

    public ObservableObject CurrentPanelContent => CurrentPanel switch
    {
        NotchPanel.Home => Home,
        NotchPanel.Focus => Focus,
        NotchPanel.Calendar => Calendar,
        NotchPanel.Clipboard => (ObservableObject?)Clipboard ?? Home,
        NotchPanel.System => SystemStats,
        NotchPanel.Shelf => Shelf,
        NotchPanel.ControlCenter => ControlCenter,
        _ => Home
    };

    [ObservableProperty]
    private NotchState _state = NotchState.Collapsed;

    [ObservableProperty]
    private NotchPanel _currentPanel = NotchPanel.Home;

    [ObservableProperty]
    private double _targetWidth = 236;

    [ObservableProperty]
    private double _targetHeight = 34;

    [ObservableProperty]
    private double _targetCornerRadius = 18;

    [ObservableProperty]
    private bool _isNotchVisible = true;

    [ObservableProperty]
    private string _title = "Koy";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClockExtras))]
    [NotifyPropertyChangedFor(nameof(ClockDisplay))]
    private string _clockTime = "";

    /// <summary>Klasik kapalı çentikte saatin yanına eklenen kısa tarih (" · 17 Kas"); kapalıysa boş.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClockExtras))]
    [NotifyPropertyChangedFor(nameof(ClockDisplay))]
    private string _clockDateSuffix = "";

    /// <summary>Klasik göz atma satırının sonuna eklenen ikinci saat (" · UTC+9 21:00"); kapalıysa boş.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClockExtras))]
    [NotifyPropertyChangedFor(nameof(ClockDisplay))]
    private string _clockPeekExtras = "";

    /// <summary>Klasik soldaki saatin ardındaki ek metin: kapalıyken kısa tarih, Peek'te varsa ikinci saat de eklenir.</summary>
    public string ClockExtras =>
        (NotchLayout.ShowPeekDetails(State, Music.HasTrack) && IdleDisplay.ShowPeekDetails(Settings.Notch.IdleDisplay))
            ? ClockDateSuffix + ClockPeekExtras
            : ClockDateSuffix;

    /// <summary>Klasik soldaki saat metni: saat + varsa kapalı tarih ve Peek ayrıntıları.</summary>
    public string ClockDisplay => ClockTime + ClockExtras;

    [ObservableProperty]
    private bool _hasBattery;

    /// <summary>Pil gösterim kararı (Core: <see cref="BatteryDisplayPolicy"/>): simge, işaret, renk, yüzde.</summary>
    [ObservableProperty]
    private BatteryDisplay _battery = BatteryDisplay.None;

    /// <summary>Pil simgesinin ipucu ("Pil durumu: tam dolu 100%").</summary>
    [ObservableProperty]
    private string _batteryTooltip = "";

    /// <summary>Boşta yerleşimi (saat, pil, simgeler) çizilsin mi: kapalıyken ve parça yokken fareyle üstüne gelince de (bkz. <see cref="NotchLayout"/>).</summary>
    public bool ShowCollapsedLayout => NotchLayout.ShowCollapsedLayout(State, Music.HasTrack);

    /// <summary>Şarkı bilgili ipucu yerleşimi çizilsin mi.</summary>
    public bool ShowPeekLayout => NotchLayout.ShowPeekLayout(State, Music.HasTrack);

    partial void OnStateChanged(NotchState value) => NotifyLayoutChanged();

    private void NotifyLayoutChanged()
    {
        OnPropertyChanged(nameof(ClockExtras));
        OnPropertyChanged(nameof(ClockDisplay));
        OnPropertyChanged(nameof(ShowCollapsedLayout));
        OnPropertyChanged(nameof(ShowPeekLayout));
        OnPropertyChanged(nameof(ShowIdlePeekDate));
        OnPropertyChanged(nameof(ShowIdleRadio));
    }

    partial void OnHasBatteryChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowIdleBattery));
        OnPropertyChanged(nameof(ShowIdleRing));
    }

    public bool IsMusicPlaying => Music.HasTrack && Music.IsPlaying;

    public event Action<double, double>? TargetSizeChanged;
    public event Action<bool>? TargetVisibilityChanged;
    public event Action<int>? PanelTransitionTriggered;
    public event Action? ShakeRequested;

    public NotchViewModel(
        AppSettings settings,
        NotchController controller,
        MusicViewModel music,
        ControlCenterViewModel controlCenter,
        StatusViewModel status,
        FocusViewModel focus,
        ShelfViewModel shelf,
        CalendarViewModel calendar,
        SystemStatsViewModel systemStats,
        QuickLaunchViewModel quickLaunch,
        ClipboardViewModel? clipboard = null,
        VisibilityController? visibility = null,
        OsdIndicatorViewModel? osd = null,
        Dispatcher? dispatcher = null,
        Koy.Core.Shell.IShellActionService? shellActions = null,
        UndoToastViewModel? undo = null)
    {
        Settings = settings;
        _controller = controller;
        _music = music;
        _controlCenter = controlCenter;
        _status = status;
        _focus = focus;
        _shelf = shelf;
        _calendar = calendar;
        _clipboard = clipboard;
        LiveBackground = new LiveBackgroundState(settings.Notch);
        if (settings.Notch.CollapsedBackground == NotchCollapsedBackground.Ambient)
            _ambientCollapsedSurface = BuildAmbientCollapsedSurface(settings.Notch.LiveBackgroundPreset);
        Home = new HomeViewModel(music, status, focus, systemStats, quickLaunch, shellActions, () => _controller.GoToPanel(NotchPanel.Focus),
            controlCenter.BluetoothDevices, settings.Notch.HomeCards) { LiveBackground = LiveBackground };
        Home.AttachCalendar(calendar.Events, OpenCalendarDay);
        Home.OpenSystemPage = () => _controller.GoToPanel(NotchPanel.System);
        Home.PropertyChanged += OnHomePropertyChanged;
        quickLaunch.HoldOpen = HoldOpenForPicker;
        _visibility = visibility ?? new VisibilityController(settings.Notch.Visibility);
        _dispatcher = dispatcher ?? (System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher);
        Undo = undo ?? new UndoToastViewModel(_dispatcher);
        // Silme yapan paneller aynı şeridi kullanır (NotchFeature bir örnek verir, araçlar vermezse kendi örneğimiz bağlanır).
        _shelf.Undo ??= Undo;
        _calendar.Undo ??= Undo;
        if (_clipboard is not null)
            _clipboard.Undo ??= Undo;
        if (_focus.Tasks is { } tasks)
            tasks.Undo ??= Undo;
        Osd = osd ?? new OsdIndicatorViewModel(_dispatcher);

        _isNotchVisible = _visibility.IsVisible;

        _controller.StateChanged += OnStateChanged;
        _controller.PanelChanged += OnPanelChanged;
        _controller.PanelTransitionTriggered += OnPanelTransitionTriggered;
        _visibility.Changed += OnVisibilityChanged;
        _music.TrackChanged += OnTrackChanged;
        _music.PropertyChanged += OnMusicPropertyChanged;
        _focus.TimerFinished += OnFocusTimerFinished;
        _focus.PropertyChanged += OnFocusPropertyChanged;
        _controller.PinnedChanged += OnPinnedChanged;
        _status.PropertyChanged += OnStatusPropertyChanged;
        Osd.CanShow = () => !_disposed && State != NotchState.Expanded;
        Osd.Activated += OnOsdActivated;
        Osd.Dismissed += OnOsdStateChanged;

        _controller.EnabledPanelsChanged += OnEnabledPanelsChanged;
        RebuildTabs();

        // Windows tepsisi gizli olduğu için Wi-Fi ve Bluetooth'un durumunu gösteren tek yer çentik.
        ShowRadioStatus = _controller.EnabledPanels.Contains(NotchPanel.ControlCenter);
        if (ShowRadioStatus && IdleDisplay.ShowRadio(Settings.Notch.IdleDisplay))
            _controlCenter.StartRadioStatus();

        UpdateClock();
        UpdateBatteryState();
        UpdateGlassSurface();
        MaterialState.Changed += OnMaterialChanged;
        Koy.App.Resources.ThemeManager.Applied += OnThemeApplied;
        UpdateTargetSize();
        UpdateActivePanels();

        if (_isNotchVisible)
        {
            StartClockTimer();
        }
    }

    private bool IsCardShown => Osd.IsActive && Osd.Type == OsdType.Card;

    private void OnOsdActivated(object? sender, EventArgs e)
    {
        // Akıllı/Fareyle modunda çentik gizli olabilir; gösterge süresince (3 sn) görünür kalsın.
        _visibility.OnMediaActivity();
        // Kart (güncelleme, bildirim) gösterildiği sürece çentik gizlenmez; başka OSD kartın yerini alırsa bırakılır.
        _visibility.SetHold(Osd.Type == OsdType.Card);
        // Kart görünürken imleç kartın ya da × düğmesinin üstüne gelince çentik kendiliğinden açılmasın. Ses/parlaklık
        // gibi düğmesiz göstergelerde bastırılmaz: tekerlekle ses değiştirirken üzerine gelince açılma bozulmasın.
        _controller.SetHoverOpenSuppressed(IsCardShown);
        UpdateTargetSize();
        UpdateActivePanels();
    }

    private void OnOsdStateChanged(object? sender, EventArgs e)
    {
        _visibility.SetHold(false);
        _controller.SetHoverOpenSuppressed(IsCardShown);
        UpdateTargetSize();
        UpdateActivePanels();
    }

    private void OnStatusPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(StatusViewModel.BatteryDisplay) or nameof(StatusViewModel.HasBattery))
        {
            UpdateBatteryState();
        }

        // Fişe takılıp çıkarılınca canlı arka plan hareket ↔ ilk kare arasında, ses spektrumu ise hareket kısıtlama kararına göre güncellenir.
        if (e.PropertyName == nameof(StatusViewModel.IsOnBattery))
            UpdateActivePanels();
    }

    private void UpdateBatteryState()
    {
        HasBattery = _status.HasBattery;
        var display = _status.BatteryDisplay;
        Battery = display;
        BatteryTooltip = BatteryText.Tooltip(display);

        if (IsIdleRing)
            UpdateBatteryRing(display);
    }

    private BatteryDisplay _ringShown = BatteryDisplay.None;
    private bool _ringBuilt;

    private void UpdateBatteryRing(BatteryDisplay display)
    {
        // Halka, yüzde ve işaret yalnız karar değişince yeniden kurulur (dondurulmuş geometri, zamanlayıcı yok).
        if (_ringBuilt && display == _ringShown)
            return;

        _ringBuilt = true;
        _ringShown = display;
        BatteryRingBrush = display.Tone switch
        {
            BatteryTone.Critical => RingLowBrush,
            BatteryTone.Warning => RingWarningBrush,
            _ => RingNormalBrush
        };
        BatteryPercentText = display.PercentText;
        BatteryMark = BatteryMarks.For(display.Overlay);
        var data = IdleDisplayFormat.ArcPath(display.Percent);
        Geometry? geometry = null;
        if (data.Length > 0)
        {
            geometry = Geometry.Parse(data);
            geometry.Freeze();
        }
        BatteryRingGeometry = geometry;
    }

    private void StartClockTimer()
    {
        if (_clockTimer is not null)
            return;

        UpdateClock();
        // Saniye gösterilirken saniyede bir; değilse dakika başına hizalı, dakikada bir uyanır (ClockTick).
        // Zamanlayıcı yalnız çentik görünürken çalışır (AGENTS #5).
        _clockTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = NextClockDelay()
        };
        _clockTimer.Tick += (_, _) => OnClockTick();
        _clockTimer.Start();
        // Saat ya da saat dilimi elle değişirse bir sonraki dakikayı beklemeden düzelt.
        Microsoft.Win32.SystemEvents.TimeChanged += OnSystemTimeChanged;
    }

    private void StopClockTimer()
    {
        if (_clockTimer is not null)
        {
            Microsoft.Win32.SystemEvents.TimeChanged -= OnSystemTimeChanged;
            _clockTimer.Stop();
            _clockTimer = null;
        }
    }

    private void OnClockTick()
    {
        UpdateClock();
        if (_clockTimer is not null)
            _clockTimer.Interval = NextClockDelay();
    }

    private TimeSpan NextClockDelay() =>
        Settings.Notch.ClockShowSeconds ? TimeSpan.FromSeconds(1) : ClockTick.DelayToNextMinute(DateTime.Now);

    // SystemEvents kendi iş parçacığında çağırır; saat UI iş parçacığında yenilenir.
    private void OnSystemTimeChanged(object? sender, EventArgs e) => RunOnUi(() =>
    {
        TimeZoneInfo.ClearCachedData();
        OnClockTick();
    });

    private void UpdateClock()
    {
        var now = DateTime.Now;
        var clock = Settings.Notch;
        ClockTime = now.ToString(ClockFormatPolicy.ResolveTimePattern(clock.ClockHourFormat, clock.ClockShowSeconds, CultureInfo.CurrentCulture), CultureInfo.CurrentCulture);
        // İkinci saat ve tarih aynı saat tikinde güncellenir; ek zamanlayıcı yok.
        var secondClock = SecondClock.Read(clock.ClockSecondTimeZoneId, DateTimeOffset.Now,
            ClockFormatPolicy.ResolveTimePattern(clock.ClockHourFormat, false, CultureInfo.CurrentCulture), CultureInfo.CurrentCulture)?.Text;
        var shortDate = IdleDisplay.ShowCollapsedDate(clock.IdleDisplay, clock.ClockShowDate)
            ? IdleDisplayFormat.ShortDate(now, CultureInfo.CurrentCulture, clock.ClockCustomDateFormat)
            : null;
        ClockDateSuffix = ClockFormatPolicy.ComposePeekLine("", shortDate, null);
        ClockPeekExtras = ClockFormatPolicy.ComposePeekLine("", null, secondClock);
        if (IsIdleRing)
        {
            var culture = IdleCulture;
            IdleDayTime = IdleDisplayFormat.DayTime(now, culture, ClockFormatPolicy.ResolveTimePattern(clock.ClockHourFormat, clock.ClockShowSeconds, culture));
            IdlePeekDate = "· " + IdleDisplayFormat.ShortDate(now, culture, clock.ClockCustomDateFormat);
            if (secondClock is not null)
                IdlePeekDate += " · " + secondClock;
        }
    }

    private void OnPinnedChanged(object? sender, EventArgs e) => RunOnUi(() =>
    {
        OnPropertyChanged(nameof(IsPinned));
        OnPropertyChanged(nameof(PinStatus));
    });

    // Zamanlayıcı çalışmaya başlayınca / durunca kapalı çentikte pil ve simgeler ile süre yer değiştirir.
    private void OnFocusPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FocusViewModel.HasRunning))
        {
            OnPropertyChanged(nameof(ShowIdleTimer));
            OnPropertyChanged(nameof(ShowIdleBattery));
            OnPropertyChanged(nameof(ShowIdleRing));
            OnPropertyChanged(nameof(ShowIdleRadio));
            UpdateActivityBubble();
        }
        else if (e.PropertyName == nameof(FocusViewModel.RunningText))
        {
            OnPropertyChanged(nameof(IdleTimerText));
        }
    }

    private void OnFocusTimerFinished()
    {
        _controller.OnTrackChanged(); // Kısa süre Peek moduna geçirir
        ShakeRequested?.Invoke();
    }

    private void OnPanelTransitionTriggered(int direction)
    {
        PanelTransitionTriggered?.Invoke(direction);
    }

    private void OnMusicPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MusicViewModel.IsPlaying) or nameof(MusicViewModel.HasTrack))
        {
            OnPropertyChanged(nameof(IsMusicPlaying));
            NotifyLayoutChanged();
            if (State == NotchState.Collapsed)
                UpdateTargetSize();
            else if (State != NotchState.Expanded)
                UpdateSurface();
        }
        else if (e.PropertyName == nameof(MusicViewModel.CollapsedAlbumBrush))
        {
            UpdateSurface();
        }
        else if (e.PropertyName == nameof(MusicViewModel.IsCardOpaque))
        {
            UpdateLiveBackground();
        }
        else if (e.PropertyName == nameof(MusicViewModel.SpectrumBrush))
        {
            OnPropertyChanged(nameof(WaveformBrush));
        }
    }

    private void OnTrackChanged()
    {
        _controller.OnTrackChanged();
        _visibility.OnMediaActivity();
    }

    // Core zamanlayıcıları (otomatik peek, fare çıkışı, medya peek) ThreadPool'dan tikler;
    // durum ve pencere nesnelerine yalnız UI thread'inden dokunulur.
    private void RunOnUi(Action action)
    {
        if (_dispatcher.CheckAccess())
        {
            action();
            return;
        }

        _dispatcher.InvokeAsync(() =>
        {
            if (!_disposed)
                action();
        });
    }

    private void OnStateChanged(object? sender, NotchState newState)
    {
        RunOnUi(() => ApplyState(newState));
    }

    private void ApplyState(NotchState newState)
    {
        // Kullanıcının son bıraktığı Ana/Müzik yüzü açılışta korunur (üstteki Müzik/Ana anahtarı her zaman görünür, yüzlere ulaşılabilir).
        if (newState == NotchState.Expanded && State != NotchState.Expanded)
            Home.Page = NotchHomePages.OnOpen(Home.Page);

        State = newState;
        // Kart çentik açılınca kalkar (açık çentik kartın yerine geçer).
        if (newState == NotchState.Expanded && Osd.Type == OsdType.Card)
            Osd.Dismiss();
        UpdateTargetSize();
        UpdateActivePanels();
        _visibility.SetExpanded(State == NotchState.Expanded);
    }

    private void OnPanelChanged(object? sender, NotchPanel newPanel)
    {
        foreach (var tab in Tabs)
            tab.IsSelected = tab.Panel == newPanel;

        CurrentPanel = newPanel;
        OnPropertyChanged(nameof(CurrentPanelContent));
        NotifyPageSwitch();
        UpdateTargetSize();
        UpdateActivePanels();
    }

    // Açık ve görünür çentikte oynar; kapanınca / gizlenince Off olur (Core kararı), görünüm kareleri bırakır.
    // Müzik yüzü opak kartla çentik zeminini örtüyorsa zemin durağan kalır (video çözülmez).
    private void UpdateLiveBackground() =>
        LiveBackground.Update(State == NotchState.Expanded, IsNotchVisible, ReduceMotion,
            isBackdropCovered: State == NotchState.Expanded && !IsSearchOpen && CurrentPanel == NotchPanel.Home
                && Home.IsMusicPage && _music.IsCardOpaque);

    private void OnEnabledPanelsChanged(object? sender, EventArgs e) => RunOnUi(RebuildTabs);

    // Sekmeler açık panellerden ve onların sırasından türer; liste değişince baştan kurulur.
    private void RebuildTabs()
    {
        Tabs.Clear();
        SideTabs.Clear();
        foreach (var panel in _controller.EnabledPanels)
        {
            var tab = NotchTabs.Create(panel, panel == _controller.CurrentPanel);
            Tabs.Add(tab);
            if (panel != NotchPanel.Home)
                SideTabs.Add(tab);
        }
    }

    private void OnHomePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HomeViewModel.Page))
        {
            NotifyPageSwitch();
            UpdateActivePanels();
        }
    }

    private void NotifyPageSwitch()
    {
        OnPropertyChanged(nameof(IsMusicPageSelected));
        OnPropertyChanged(nameof(IsHomePageSelected));
    }

    /// <summary>Ortadaki anahtar: Ana sekmesine geçer ve istenen yüzü gösterir.</summary>
    [RelayCommand]
    private void ShowHomePage(NotchHomePage page)
    {
        Home.Page = page;
        _controller.GoToPanel(NotchPanel.Home);
    }

    // Ana'daki etkinliğe tıklanınca Takvim o günde açılır.
    private void OpenCalendarDay(DateOnly day)
    {
        _calendar.SelectDayCommand.Execute(day);
        _calendar.SetViewCommand.Execute(Koy.Core.Calendar.CalendarViewMode.Month);
        _controller.GoToPanel(NotchPanel.Calendar);
    }

    private void UpdateActivePanels()
    {
        UpdateLiveBackground();
        // Hangi servisin çalışacağı Core'da (NotchServicePolicy, AGENTS #5 tablosu); burada yalnız iletilir.
        var d = NotchServicePolicy.Decide(new NotchServiceInput(
            State, IsSearchOpen, IsNotchVisible, CurrentPanel,
            Home.IsMusicPage, Home.IsHomePage, Home.ShowSystemCard,
            Settings.Music.ShowWaveform, ReduceMotion, Osd.IsActive));

        Undo.SetActive(d.UndoActive);
        _music.SetSpectrumAllowed(d.SpectrumAllowed);
        _music.Lyrics.SetAllowed(Settings.Music.LyricsEnabled);
        _music.SetVinyl(Settings.Music.VinylMode);
        _music.SetActive(d.MusicActive);
        _music.SetCollapsedSpectrumActive(d.CollapsedSpectrumActive);
        _status.SetActive(d.StatusActive);
        _controlCenter.SetActive(d.ControlCenterActive);
        _focus.SetViewing(d.FocusPageViewing, d.FocusTimerVisible);

        SystemStats.SetActive(d.SystemStatsActive);
        Home.QuickLaunch.SetActive(d.HomeFaceActive);
        Home.SetActive(d.HomeFaceActive);
        // Kulaklık kartı yalnız Ana yüzü görünürken Bluetooth izleyicisini ister (Kontrol kendi "control" sahibiyle ister).
        _controlCenter.BluetoothDevices.SetViewing("home", d.HomeFaceActive);
        _focus.Tasks?.SetActive(d.TasksActive);
        _calendar.SetActive(d.CalendarActive);
        _clipboard?.SetActive(d.ClipboardActive);
    }

    private void OnVisibilityChanged(object? sender, VisibilityResult result)
    {
        RunOnUi(() => ApplyVisibility(result));
    }

    private void ApplyVisibility(VisibilityResult result)
    {
        IsNotchVisible = result.IsVisible;
        UpdateActivePanels();
        if (IsNotchVisible)
            StartClockTimer();
        else
            StopClockTimer();

        TargetVisibilityChanged?.Invoke(IsNotchVisible);
    }

    public void UpdateTargetSize()
    {
        // Boyutlar Core'da (NotchSizePolicy); köşe yarıçapı biçime göre aynı yerden.
        var size = NotchSizePolicy.Resolve(State, Osd.IsActive, Osd.Type == OsdType.Card, IsMusicPlaying);
        TargetWidth = size.Width;
        TargetHeight = size.Height;
        TargetCornerRadius = IsGraphite ? NotchGraphite.CornerRadius(size) : NotchSizePolicy.CornerRadius(Settings.Notch.Style, size);
        UpdateActivityBubble();

        UpdateSurface();
        TargetSizeChanged?.Invoke(TargetWidth, TargetHeight);
    }

    // --- İKİNCİ ETKİNLİK KABARCIĞI (Grafit) ---
    // Kapalı çentik müziği gösterirken zamanlayıcı da çalışıyorsa süre adanın sağında ayrık kabarcığa çıkar; hareketi
    // NotchWindow sürer. Karar Core'da (NotchGraphite.ShowSecondActivity).

    /// <summary>Grafit'te ikinci etkinlik kabarcığı görünsün mü.</summary>
    [ObservableProperty]
    private bool _showActivityBubble;

    private void UpdateActivityBubble() =>
        ShowActivityBubble = IsGraphite && NotchGraphite.ShowSecondActivity(State, Osd.IsActive, IsMusicPlaying, _focus.HasRunning);

    /// <summary>Kabarcığa tıklayınca çentik Odak sayfasında açılır.</summary>
    [RelayCommand]
    private void OpenFocus() => _controller.Expand(NotchPanel.Focus);

    // --- MALZEME (Katı / Buzlu / Cam) ---
    // Kapalı çentik, Peek ve HUD fiziksel çentik yanılsaması için hep opak taban renk; açık çentik ve kart etkin malzemenin
    // opaklığında (onaylı kaynak CamDurumlar.dc.html). Geçiş durum değişimiyle anlık; boyut yayı aynı kalır, Storyboard yok.
    // Taban renk KoyNotchSurface kaynağından okunur (varsayılan #0A0A0B); tema paketi ya da kullanıcı stil dosyası onu
    // değiştirince ThemeManager.Applied ile yenilenir. Malzeme opaklığı taban rengin RGB'sine uygulanır.

    private const string SurfaceResourceKey = "KoyNotchSurface";
    private static readonly Color DefaultSurfaceColor = Color.FromRgb(0x0A, 0x0A, 0x0B);
    private static readonly Brush DefaultSurface = FrozenArgb(0xFF, DefaultSurfaceColor.R, DefaultSurfaceColor.G, DefaultSurfaceColor.B);

    private Brush _opaqueSurface = DefaultSurface;
    private Brush _glassSurface = DefaultSurface;
    private Brush? _ambientCollapsedSurface;

    /// <summary>Çentik şeklinin zemini.</summary>
    [ObservableProperty]
    private Brush _surfaceBrush = DefaultSurface;

    private static readonly Color GraphiteSurfaceColor = Color.FromRgb(0x13, 0x12, 0x14);

    // Grafit'te ada rengi sabit #131214 (tasarım dili); malzeme opaklığı yine uygulanır.
    private Color ReadSurfaceColor() =>
        IsGraphite ? GraphiteSurfaceColor
        : System.Windows.Application.Current?.TryFindResource(SurfaceResourceKey) is SolidColorBrush b ? b.Color : DefaultSurfaceColor;

    private static SolidColorBrush FrozenArgb(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private void UpdateGlassSurface()
    {
        var level = MaterialState.ForNotch(Settings);
        var baseColor = ReadSurfaceColor();
        _opaqueSurface = FrozenArgb(0xFF, baseColor.R, baseColor.G, baseColor.B);
        _glassSurface = level == Koy.Core.Appearance.MaterialLevel.Solid
            ? _opaqueSurface
            : FrozenArgb(Koy.Core.Appearance.MaterialSetting.LayeredAlpha(level), baseColor.R, baseColor.G, baseColor.B);
        // Albüm rengi müzik kartı da aynı opaklıkta (kart yalnız açık çentikte görünür).
        _music.SetCardAlpha(Koy.Core.Appearance.MaterialSetting.LayeredAlpha(level));
    }

    private void UpdateSurface()
    {
        if (Osd.IsActive)
        {
            SurfaceBrush = Osd.Type == OsdType.Card ? _glassSurface : _opaqueSurface;
            return;
        }

        SurfaceBrush = State == NotchState.Expanded ? _glassSurface : ResolveCollapsedSurface();
    }

    private Brush ResolveCollapsedSurface() => Settings.Notch.CollapsedBackground switch
    {
        // Albüm rengi yalnız çalarken: duraklatılınca çentik varsayılan zemine döner.
        NotchCollapsedBackground.AlbumColor when _music.HasTrack && _music.IsPlaying && _music.CollapsedAlbumBrush is not null
            => _music.CollapsedAlbumBrush,
        NotchCollapsedBackground.Ambient when _ambientCollapsedSurface is not null
            => _ambientCollapsedSurface,
        _ => _opaqueSurface,
    };

    private static Brush BuildAmbientCollapsedSurface(string? presetId)
    {
        // Kapalı çentikte video ve zamanlayıcı açılmaz (AGENTS #5/#6); yalnız seçilen önayarın statik ve okunabilir tonu kullanılır.
        var stops = CollapsedBackgroundPolicy.ResolveAmbientStops(presetId);
        if (stops.Count == 1)
            return FrozenArgb(0xFF, stops[0].R, stops[0].G, stops[0].B);

        var gradient = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(1, 0),
        };
        var last = stops.Count - 1;
        for (var i = 0; i < stops.Count; i++)
        {
            var c = stops[i];
            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(c.R, c.G, c.B), (double)i / last));
        }
        gradient.Freeze();
        return gradient;
    }

    private void OnThemeApplied()
    {
        OnMaterialChanged();
        OnPropertyChanged(nameof(WaveformBrush));
    }

    private void OnMaterialChanged()
    {
        UpdateGlassSurface();
        UpdateSurface();
    }

    // Dosya seçici açıkken fare çentikten ayrılır; çentik kapanıp seçiciyi yetim bırakmasın diye geçici olarak açık tutulur.
    // Kullanıcının iğnesinden (IsPinned) ayrı sayaçlı tutma: iğne simgesi yanmaz, seçici kapanınca normal davranış döner.
    private void HoldOpenForPicker(bool hold)
    {
        if (hold)
            _controller.HoldOpen();
        else
            _controller.ReleaseHold();
    }

    public void ShowVolume(float volume, bool isMuted) => Osd.ShowVolume(volume, isMuted);
    public void ShowBrightness(int brightness) => Osd.ShowBrightness(brightness);
    public void ShowBattery(BatteryAlertKind kind, int percent) => Osd.ShowBattery(kind, percent);
    public void ShowBluetoothDevice(string name, bool connected, int? battery) => Osd.ShowBluetoothDevice(name, connected, battery);

    /// <summary>Çentiği açıp arama panelini gösterir. <paramref name="factory"/> yalnız ilk açılışta çalışır.</summary>
    public void OpenSearch(Func<SearchViewModel> factory, nint previousWindow, string? initialQuery)
    {
        if (_search is null)
        {
            _search = factory();
            _search.CloseRequested += restoreFocus => CloseSearch(restoreFocus);
            OnPropertyChanged(nameof(Search));
        }

        _windowBeforeSearch = previousWindow;
        _controller.Expand();
        _controller.HoldOpen();
        _search.Open(initialQuery);
        OnPropertyChanged(nameof(IsSearchOpen));
        UpdateActivePanels();
    }

    /// <summary>Panel açıkken sorguyu değiştirmeden odağı alır ya da verilen metni yazar.</summary>
    public void CloseSearch(bool restoreFocus)
    {
        if (!IsSearchOpen)
            return;

        _search!.Close();
        OnPropertyChanged(nameof(IsSearchOpen));
        _controller.ReleaseHold();
        if (!_controller.IsPinned)
            _controller.Collapse();
        UpdateActivePanels();

        SearchClosed?.Invoke(restoreFocus ? _windowBeforeSearch : 0);
    }

    public void ExpandToShelf()
    {
        _controller.Expand(NotchPanel.Shelf);
    }

    /// <summary>Çentiği doğrudan Müzik sayfasında (Ana › Müzik) açar; gizliyse görünür kılar.</summary>
    public void ExpandToMusic()
    {
        _visibility.OnMediaActivity();
        Home.Page = NotchHomePage.Music;
        _controller.Expand(NotchPanel.Home);
    }

    [RelayCommand]
    private void NextPanel() => _controller.NextPanel();

    [RelayCommand]
    private void SelectTab(NotchPanel panel) => _controller.GoToPanel(panel);

    /// <summary>Kapalı çentikteki Wi-Fi / Bluetooth simgesine tıklanınca çentik Kontrol sekmesinde açılır.</summary>
    [RelayCommand]
    private void OpenControlCenter() => _controller.Expand(NotchPanel.ControlCenter);

    /// <summary>"Çentiği açık tut" düğmesi.</summary>
    [RelayCommand]
    private void TogglePinned() => _controller.TogglePinned();

    [RelayCommand]
    private void PreviousPanel() => _controller.PreviousPanel();

    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    private void OpenSettings()
    {
        KoyWindow.ShowInstance(1);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        MaterialState.Changed -= OnMaterialChanged;
        Koy.App.Resources.ThemeManager.Applied -= OnThemeApplied;
        StopClockTimer();
        _controller.StateChanged -= OnStateChanged;
        _controller.PanelChanged -= OnPanelChanged;
        Home.PropertyChanged -= OnHomePropertyChanged;
        _controller.EnabledPanelsChanged -= OnEnabledPanelsChanged;
        _controller.PanelTransitionTriggered -= OnPanelTransitionTriggered;
        _visibility.Changed -= OnVisibilityChanged;
        _music.TrackChanged -= OnTrackChanged;
        _music.PropertyChanged -= OnMusicPropertyChanged;
        _focus.TimerFinished -= OnFocusTimerFinished;
        _focus.PropertyChanged -= OnFocusPropertyChanged;
        _controller.PinnedChanged -= OnPinnedChanged;
        _status.PropertyChanged -= OnStatusPropertyChanged;
        Osd.Activated -= OnOsdActivated;
        Osd.Dismissed -= OnOsdStateChanged;
        Osd.Dispose();
        _controller.Dispose();
        _visibility.Dispose();
        _music.Dispose();
        _controlCenter.Dispose();
        _status.Dispose();
        _focus.Dispose();
        _shelf.Dispose();
        _calendar.Dispose();
        _clipboard?.Dispose();
        Undo.Dispose();
        _search?.Dispose();
        Home.Dispose();
    }
}
