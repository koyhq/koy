using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Koy.Core.Notch;
using Koy.App.Resources;
using Koy.Core.Appearance;
using Koy.Core.Dock;
using Koy.Core.Dock.SystemArea;
using Koy.Core.Media;
using Koy.Core.Settings;
using Koy.Core.Uninstall;
using Koy.Core.Updates;
using Koy.Core.Visibility;
using Koy.Core.Weather;
using Koy.Core.Voice;
using Koy.App.Features.Extensions;
using Koy.App.Features.Notch;
using Koy.App.Features.Notch.LiveBackground;
using Koy.Core.Notifications;
using Koy.Platform.Notifications;
using Koy.Platform.Shell;

namespace Koy.App.Features.Settings;

public sealed partial class KoyWindowViewModel : ObservableObject
{
    private readonly SettingsStore _store;
    public SettingsStore Store => _store;

    /// <summary>Kısayollar sayfası: tuş yakalama, kayıt ve hata durumu.</summary>
    public ShortcutsViewModel Shortcuts { get; }
    public ProfilesViewModel Profiles { get; }

    /// <summary>Eklentiler sayfası: mağaza, kurulu eklentiler, kur / uygula / kaldır.</summary>
    public ExtensionStoreViewModel Extensions { get; }

    /// <summary>Kısayollar sayfasındaki ekran köşeleri bölümü.</summary>
    public HotCornersViewModel HotCorners { get; }
    public RulesViewModel Rules { get; }

    /// <summary>Ekranlar sayfası: monitör şeması ve ekran başına ayarlar.</summary>
    public DisplaysViewModel Displays { get; }

    /// <summary>Çentik sayfası › Hava durumu: konum anahtarı ve şehir arama.</summary>
    public WeatherLocationViewModel Weather { get; }

    /// <summary>Çentik sayfası › Takvim hesapları: Google ve Outlook OAuth bağlantısı.</summary>
    public CalendarAccountsViewModel CalendarAccounts { get; }

    [ObservableProperty]
    private int _selectedPageIndex; // 0: Genel, 1: Çentik, 2: Dock, 3: Ekranlar, 4: Görünüm, 5: Kısayollar, 6: Dikte, 7: Performans, 8: Hakkında

    // Alt sekme dizinleri (yalnız arayüz durumu, ayar dosyasına yazılmaz).
    [ObservableProperty]
    private int _generalSubTabIndex;

    [ObservableProperty]
    private int _notchSubTabIndex;

    [ObservableProperty]
    private int _dockSubTabIndex;

    [ObservableProperty]
    private int _appearanceSubTabIndex;

    // --- GENEL ---
    [ObservableProperty]
    private bool _runAtStartup;

    private bool _lastSavedRunAtStartup;

    [ObservableProperty]
    private bool _hideWindowsTaskbar = true;

    [ObservableProperty]
    private bool _developerMode;

    partial void OnDeveloperModeChanged(bool value)
    {
        if (!value && SelectedPageIndex == AdvancedPageIndex)
            SelectedPageIndex = 8;
    }

    // --- GELİŞMİŞ SAYFASI VE CANLI YENİDEN YÜKLEME (issue #69) ---

    /// <summary>Gelişmiş sayfasının dizini; mevcut sayfaların dizinleri değişmesin diye en sona eklendi.</summary>
    public const int AdvancedPageIndex = 9;

    /// <summary>Eklentiler sayfasının dizini (kenar çubuğunda Görünüm'den sonra durur, dizin yine de en sona eklendi).</summary>
    public const int ExtensionsPageIndex = 10;

    // Diskteki son bilinen ayarlar (yüklenen ya da bu pencerenin yazdığı); canlı yeniden yükleme aynıysa iş yapmaz.
    private AppSettings? _lastKnown;

    public string SettingsFilePath => _store.Path;

    [ObservableProperty]
    private IReadOnlyList<AdvancedSettingRow> _advancedRows = [];

    [ObservableProperty]
    private IReadOnlyList<AdvancedSettingGroupRow> _advancedGroups = [];

    [ObservableProperty]
    private string _advancedFilter = "";

    partial void OnAdvancedFilterChanged(string value) => RebuildAdvancedRows();

    /// <summary>Dış düzenlenen settings.json okunamadı; son geçerli ayarlar korunuyor.</summary>
    [ObservableProperty]
    private bool _settingsFileInvalid;

    /// <summary>settings.json yazılamadı (kilit, salt okunur, disk dolu); değişiklikler yalnız bellekte. Kayıt toparlanınca kalkar.</summary>
    [ObservableProperty]
    private bool _settingsSaveFailed;

    // Kayıt hatası herhangi bir iş parçacığından gelebilir; özellik arayüz iş parçacığında değişsin.
    private void OnStoreSaveFailed(Exception _) => SetSaveFailed(true);

    private void OnStoreSaveRecovered() => SetSaveFailed(false);

    private void SetSaveFailed(bool failed)
    {
        if (System.Windows.Application.Current is { } app)
            app.Dispatcher.InvokeAsync(() => SettingsSaveFailed = failed);
    }

    // Kendi arayüzü olan ayarlar Gelişmiş tablosuna girmez: VM özellikleri düz v3 adlarıyla SettingsKeyMap'te.
    private static readonly string[] DedicatedUiKeys =
        SettingsKeyMap.DedicatedKeys.ToArray();

    private void RebuildAdvancedRows()
    {
        if (SelectedPageIndex != AdvancedPageIndex)
        {
            AdvancedRows = [];
            AdvancedGroups = [];
            return;
        }

        var filter = AdvancedFilter.Trim();
        var allSettings = AdvancedSettings.List(_store.Load(), DedicatedUiKeys);

        var filteredSettings = allSettings
            .Where(r => filter.Length == 0
                        || r.Key.Contains(filter, StringComparison.OrdinalIgnoreCase)
                        || r.Title.Contains(filter, StringComparison.OrdinalIgnoreCase)
                        || r.SectionTitle.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var rows = filteredSettings
            .Select(r => new AdvancedSettingRow(r, ApplyAdvanced, ResetAdvanced))
            .ToList();

        AdvancedRows = rows;

        AdvancedGroups = rows
            .GroupBy(r => (r.Section, r.SectionTitle))
            .Select(g => new AdvancedSettingGroupRow(g.Key.Section, g.Key.SectionTitle, g.ToList()))
            .ToList();
    }

    private AdvancedSettingError ApplyAdvanced(string key, string text)
    {
        var error = AdvancedSettings.TrySet(_store.Load(), key, text, out var updated);
        if (error == AdvancedSettingError.None)
            CommitExternalSettings(updated);
        return error;
    }

    private AdvancedSettingError ResetAdvanced(string key)
    {
        var error = AdvancedSettings.Reset(_store.Load(), key, out var updated);
        if (error == AdvancedSettingError.None)
            CommitExternalSettings(updated);
        return error;
    }

    // Gelişmiş tablodan yazılan ayar: kaydedilir, pencere ve özellikler yeni değerle kurulur (alan her şey olabilir).
    // Tablo bir sonraki tura bırakılır; satırın kendi bağlaması sürerken liste değiştirilmez.
    private void CommitExternalSettings(AppSettings updated)
    {
        _store.Save(updated);
        ApplyLoadedSettings();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(RebuildAdvancedRows);
    }

    private void ApplyLoadedSettings()
    {
        LoadFromSettings();
        // Ekranlar sayfasının kartları LoadFromSettings'te yenilenmez; sıfırlanan monitör ayarını göstersin.
        Displays.Refresh();
        SettingsSaved?.Invoke();
        if (Application.Current is { } current)
            ThemeManager.Apply(current, _store.Load());
        if (Application.Current is App app)
            app.ReloadAllFeatures();
    }

    /// <summary>
    /// settings.json dışarıdan değişti (Koy penceresi açıkken dosya izleyicisi çağırır). Koy'un kendi kaydı yok sayılır;
    /// dosya okunamıyor ya da tek bir alanı bile tanınmıyorsa yüklenmez, kısa bir uyarı gösterilir.
    /// </summary>
    public void ReloadFromDiskIfChanged()
    {
        if (_store.IsOwnWrite())
            return;

        if (!_store.TryReadStrict(out var disk))
        {
            SettingsFileInvalid = true;
            return;
        }

        SettingsFileInvalid = false;
        if (Equals(disk, _lastKnown))
            return;

        ApplyLoadedSettings();
        RebuildAdvancedRows();
    }

    // --- UYGULA / GERİ AL (issue #69) ---
    // Riskli ayar (bugün yalnız görev çubuğunu gizleme): değişiklik hemen uygulanır, kullanıcı ~15 sn içinde
    // onaylamazsa önceki değere dönülür. Karar Core'da (ApplyRevertPolicy); zamanlayıcı yalnız bekleyen değişiklik
    // varken çalışır, karar verilince durur (AGENTS #5).
    private bool? _revertHideTaskbarTo;
    private DateTimeOffset _appliedAt;
    private System.Windows.Threading.DispatcherTimer? _applyRevertTimer;
    private bool _applyingRevert;

    [ObservableProperty]
    private bool _isApplyRevertPending;

    [ObservableProperty]
    private int _applyRevertSecondsLeft;

    partial void OnHideWindowsTaskbarChanged(bool oldValue, bool newValue)
    {
        if (_isLoading || _applyingRevert)
            return;

        // Bekleyen bir değişiklik varken yeniden değişirse ilk (bilinen iyi) değer korunur.
        _revertHideTaskbarTo ??= oldValue;
        if (_revertHideTaskbarTo == newValue)
        {
            StopApplyRevert();
            return;
        }

        _appliedAt = DateTimeOffset.UtcNow;
        _applyRevertTimer ??= CreateApplyRevertTimer();
        _applyRevertTimer.Start();
        ApplyRevertSecondsLeft = (int)Math.Ceiling(ApplyRevertPolicy.DefaultTimeout.TotalSeconds);
        IsApplyRevertPending = true;
    }

    private System.Windows.Threading.DispatcherTimer CreateApplyRevertTimer()
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => DecideApplyRevert(ApplyRevertChoice.None);
        return timer;
    }

    private void DecideApplyRevert(ApplyRevertChoice choice)
    {
        if (_revertHideTaskbarTo is not { } previous)
        {
            StopApplyRevert();
            return;
        }

        var now = DateTimeOffset.UtcNow;
        switch (ApplyRevertPolicy.Decide(_appliedAt, now, choice, ApplyRevertPolicy.DefaultTimeout))
        {
            case ApplyRevertDecision.Wait:
                ApplyRevertSecondsLeft = (int)Math.Ceiling(ApplyRevertPolicy.Remaining(_appliedAt, now, ApplyRevertPolicy.DefaultTimeout).TotalSeconds);
                break;
            case ApplyRevertDecision.Keep:
                StopApplyRevert();
                break;
            case ApplyRevertDecision.Revert:
                StopApplyRevert();
                _applyingRevert = true;
                try
                {
                    // Normal kaydetme ve dock yeniden kurma yolundan geçer (OnPropertyChanged).
                    HideWindowsTaskbar = previous;
                }
                finally
                {
                    _applyingRevert = false;
                }
                break;
        }
    }

    private void StopApplyRevert()
    {
        _applyRevertTimer?.Stop();
        _revertHideTaskbarTo = null;
        IsApplyRevertPending = false;
    }

    [RelayCommand]
    private void ConfirmApplyRevert() => DecideApplyRevert(ApplyRevertChoice.Confirm);

    [RelayCommand]
    private void RevertApplyRevert() => DecideApplyRevert(ApplyRevertChoice.Revert);

    [ObservableProperty]
    private string _language = AppLanguage.SystemDefault;

    [ObservableProperty]
    private bool _autoCheckUpdates = true;

    [ObservableProperty]
    private bool _autoInstallUpdates;

    [ObservableProperty]
    private UpdateChannel _updateChannel = UpdateChannel.Stable;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LastCheckText), nameof(AboutStatusText), nameof(CheckButtonText), nameof(CanCheckUpdates))]
    [NotifyCanExecuteChangedFor(nameof(CheckUpdatesCommand))]
    private bool _isCheckingUpdates;

    /// <summary>Son denetimin gerçek durumu; hiç denetim yapılmadıysa "Henüz denetlenmedi".</summary>
    public string LastCheckText
    {
        get
        {
            if (IsCheckingUpdates)
                return Strings.Get("UpdateChecking");
            return UpdateStatus.LastResult switch
            {
                UpdateCheckResult.Failed => Strings.Get("UpdateCheckFailed"),
                UpdateCheckResult.NotInstalled => Strings.Get("UpdateNotInstalled"),
                UpdateCheckResult.UpdateReady => Strings.Get("UpdateReadyOnExit"),
                _ when UpdateStatus.LastCheck is { } t => string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Get("UpdateLastCheck"), FormatCheckTime(t, DateTime.Now)),
                _ => Strings.Get("UpdateNeverChecked")
            };
        }
    }

    public string CheckButtonText => Strings.Get(IsCheckingUpdates ? "UpdateChecking" : "CheckNow");
    public bool CanCheckUpdates => !IsCheckingUpdates;

    private static string FormatCheckTime(DateTime t, DateTime now) =>
        t.Date == now.Date
            ? string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Get("UpdateToday"), t.ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture))
            : t.ToString("d MMM HH:mm", System.Globalization.CultureInfo.CurrentCulture);

    // --- ÇENTİK ---
    [ObservableProperty]
    private bool _notchEnabled = true;

    [ObservableProperty]
    private VisibilityMode _notchVisibility = VisibilityMode.Fixed;

    [ObservableProperty]
    private bool _notchHideInFullscreen = true;

    [ObservableProperty]
    private bool _notchEdgeLine;

    [ObservableProperty]
    private NotchEdgeLineColor _notchEdgeLineColor = NotchEdgeLineColor.NotchSurface;

    [ObservableProperty]
    private int _notchEdgeLineThickness = Koy.Core.Notch.NotchEdgeLine.DefaultThickness;

    [ObservableProperty]
    private IdleDisplayMode _idleDisplayMode;

    [ObservableProperty]
    private NotchStyleMode _notchStyle = NotchStyleMode.Pinned;

    /// <summary>0.3 Grafit Ada çentik görünümü (önizleme, varsayılan kapalı).</summary>
    [ObservableProperty]
    private bool _notchGraphiteDesign;

    [ObservableProperty]
    private bool _musicShowWaveform = true;

    [ObservableProperty]
    private bool _musicLyricsEnabled;

    [ObservableProperty]
    private MusicCardStyle _musicCardStyle = MusicCardStyle.Tinted;

    [ObservableProperty]
    private NotchVisualizerStyle _visualizerStyle = NotchVisualizerStyle.Bars;

    [ObservableProperty]
    private NotchVisualizerColorSource _visualizerColorSource = NotchVisualizerColorSource.Accent;

    [ObservableProperty]
    private int _visualizerBarCount = 5;

    // ---- Canlı arka plan (issue #67). Kararlar ve doğrulama Core'da (LiveBackground*); burası yalnız bağlar. ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLiveBackgroundEnabled))]
    [NotifyPropertyChangedFor(nameof(IsAmbientPresetEnabled))]
    private LiveBackgroundTarget _liveBackgroundTarget = LiveBackgroundTarget.None;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLiveBackgroundFileSource))]
    [NotifyPropertyChangedFor(nameof(IsLiveBackgroundAmbientSource))]
    [NotifyPropertyChangedFor(nameof(ShowAmbientPresetPicker))]
    [NotifyPropertyChangedFor(nameof(LiveBackgroundFileMessage))]
    private LiveBackgroundSourceKind _liveBackgroundSource = LiveBackgroundSourceKind.BuiltInAmbient;

    [ObservableProperty]
    private string _liveBackgroundPreset = LiveBackgroundPresets.DefaultId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LiveBackgroundFileName))]
    [NotifyPropertyChangedFor(nameof(LiveBackgroundFileMessage))]
    private string _liveBackgroundFilePath = "";

    [ObservableProperty]
    private int _liveBackgroundScrimPercent = LiveBackgroundLimits.DefaultScrimPercent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAmbientPresetEnabled))]
    [NotifyPropertyChangedFor(nameof(ShowAmbientPresetPicker))]
    private NotchCollapsedBackground _notchCollapsedBackground = NotchCollapsedBackground.AlbumColor;

    public bool IsLiveBackgroundEnabled => LiveBackgroundTarget != LiveBackgroundTarget.None;
    public bool IsLiveBackgroundFileSource => LiveBackgroundSource == LiveBackgroundSourceKind.LocalFile;
    public bool IsLiveBackgroundAmbientSource => LiveBackgroundSource == LiveBackgroundSourceKind.BuiltInAmbient;
    public bool IsAmbientPresetEnabled => IsLiveBackgroundEnabled || NotchCollapsedBackground == NotchCollapsedBackground.Ambient;
    public bool ShowAmbientPresetPicker => IsLiveBackgroundAmbientSource || NotchCollapsedBackground == NotchCollapsedBackground.Ambient;

    /// <summary>Önayar seçici: kimlik + yerelleştirilmiş ad (dil değişince yeniden hesaplanır).</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "XAML binding")]
    public IReadOnlyList<LiveBackgroundPresetOption> LiveBackgroundPresetOptions =>
        LiveBackgroundPresets.All.Select(p => new LiveBackgroundPresetOption(p.Id, Strings.Get(p.NameKey))).ToList();

    /// <summary>Eklenti mağazasından veya karttan canlı arka plan önayarını uygular; hedef kapalıysa Çentik olarak açar.</summary>
    [RelayCommand]
    private void SelectLiveBackgroundPreset(string? presetId)
    {
        if (string.IsNullOrWhiteSpace(presetId))
            return;

        LiveBackgroundSource = LiveBackgroundSourceKind.BuiltInAmbient;
        LiveBackgroundPreset = presetId;
        if (LiveBackgroundTarget == LiveBackgroundTarget.None)
            LiveBackgroundTarget = LiveBackgroundTarget.Notch;
    }

    /// <summary>Perde yüzdesi seçenekleri.</summary>
    public int[] LiveBackgroundScrimOptions { get; } = [40, 50, 60, 65, 70, 80, 90];

    public string LiveBackgroundFileName => string.IsNullOrWhiteSpace(LiveBackgroundFilePath)
        ? Strings.Get("LiveBgNoFile")
        : System.IO.Path.GetFileName(LiveBackgroundFilePath);

    /// <summary>Seçili dosyanın doğrulama sonucu (boş = sorun yok ya da dosya seçilmemiş). Doğrulama Core'dadır.</summary>
    public string LiveBackgroundFileMessage => !IsLiveBackgroundFileSource || string.IsNullOrWhiteSpace(LiveBackgroundFilePath)
        ? ""
        : LiveBackgroundMessages.For(LiveBackgroundFileValidator.Validate(
            LiveBackgroundFilePath,
            // Boyut yalnız yol metni geçerliyse okunur: UNC / URL yoluna ağ erişimi yapılmaz.
            LiveBackgroundFileValidator.Validate(LiveBackgroundFilePath, 1) == LiveBackgroundFileError.None
                ? LiveBackgroundState.FileLength(LiveBackgroundFilePath)
                : 1));

    /// <summary>"Dosya seç" düğmesi. Yalnız kullanıcı tıklamasından çağrılır (ayar yüklenirken dosya penceresi açılmasın).</summary>
    [RelayCommand]
    public void PickLiveBackgroundFile()
    {
        if (_isLoading)
            return;

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Strings.Get("LiveBgPickTitle"),
            Filter = string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Get("LiveBgPickFilter"), LiveBackgroundFileValidator.DialogPattern),
            CheckFileExists = true
        };

        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        var accepted = owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();

        // Geçersiz dosya da yola yazılır: neden mesajı satırda görünür, çentik yalnız geçerliyse çizer.
        if (accepted == true)
        {
            LiveBackgroundFilePath = dialog.FileName;
            LiveBackgroundSource = LiveBackgroundSourceKind.LocalFile;
        }
    }

    [ObservableProperty]
    private bool _showVolumeOsd = true;

    [ObservableProperty]
    private bool _showBrightnessOsd = true;

    [ObservableProperty]
    private bool _showPrivacyIndicator = true;

    /// <summary>Windows bildirimleri çentikte kart olarak görünsün (<c>AppSettings.NotchShowNotifications</c>).</summary>
    [ObservableProperty]
    private bool _notchShowNotifications = true;

    [ObservableProperty]
    private bool _notchNotificationsHideBody;

    /// <summary>Yeni ekran görüntüsü için çentikte kart (<c>NotchSettings.ShowScreenshotCard</c>).</summary>
    [ObservableProperty]
    private bool _notchShowScreenshotCard = true;

    /// <summary>Ayar açık ama Windows bildirim izni yok (reddedildi ya da okunamadı): sayfada açıklama satırı çıkar.</summary>
    [ObservableProperty]
    private bool _notificationsPermissionMissing;

    [ObservableProperty]
    private bool _panelFocus = true;

    [ObservableProperty]
    private bool _panelShelf = true;

    [ObservableProperty]
    private bool _panelCalendar = true;

    [ObservableProperty]
    private bool _panelControlCenter = true;

    [ObservableProperty]
    private bool _panelClipboard = true;

    [ObservableProperty]
    private bool _panelSystem = true;

    /// <summary>
    /// Pano geçmişi (<c>AppSettings.ClipboardHistoryEnabled</c>). Kapalıyken pano dinlenmez ve Pano sekmesi görünmez;
    /// değişince çentik yeniden kurulur (servis alınır ya da bırakılır).
    /// </summary>
    [ObservableProperty]
    private bool _clipboardHistoryEnabled = true;

    [ObservableProperty]
    private NotchOpenBehavior _notchOpenBehavior = NotchOpenBehavior.Click;

    // --- ÇENTİK DÜZENİ (issue #78) ---
    public IReadOnlyList<int> NotchDelayOptions { get; } = [0, 150, 300, 400, 500, 800, 1200, 2000];

    [ObservableProperty]
    private int _notchOpenDelayMs;

    [ObservableProperty]
    private int _notchCloseDelayMs = NotchOpenPolicy.DefaultCloseDelayMs;

    [ObservableProperty]
    private NotchTabBarStyle _notchTabBarStyle = NotchTabBarStyle.IconOnly;

    /// <summary>Sekme sırası satırları (bütün paneller, görünürlükten bağımsız).</summary>
    public ObservableCollection<NotchTabOrderItem> NotchTabOrder { get; } = [];

    /// <summary>Sıra değişince artar; kaydı ve çentiğin yeniden kurulmasını tetikler.</summary>
    [ObservableProperty]
    private int _notchTabOrderVersion;

    private List<string> _panelOrder = [];

    private void LoadTabOrder(IEnumerable<string>? order)
    {
        _panelOrder = NotchPanels.NormalizeOrder(order).Select(NotchPanels.ToKey).ToList();
        NotchTabOrder.Clear();
        foreach (var panel in NotchPanels.NormalizeOrder(_panelOrder))
            NotchTabOrder.Add(new NotchTabOrderItem(panel, NotchTabOrderItem.LabelOf(panel)));
    }

    [RelayCommand]
    private void MoveTabUp(NotchPanel panel) => MoveTab(panel, -1);

    [RelayCommand]
    private void MoveTabDown(NotchPanel panel) => MoveTab(panel, 1);

    // Dosyadaki (elle yazılmış) gecikme listede yoksa en yakın seçenek gösterilir; kaydedilince o değer yazılır.
    private int NearestDelay(int ms)
    {
        var clamped = NotchOpenPolicy.ClampDelay(ms);
        return NotchDelayOptions.OrderBy(o => Math.Abs(o - clamped)).First();
    }

    private void MoveTab(NotchPanel panel, int step)
    {
        var moved = NotchPanels.Move(_panelOrder, panel, step);
        if (moved.SequenceEqual(_panelOrder))
            return;

        LoadTabOrder(moved);
        NotchTabOrderVersion++;
    }

    /// <summary>Ana sayfa kartları satırları (bütün kartlar, görünürlük ve sıra ayarı).</summary>
    public ObservableCollection<HomeCardOrderItem> HomeCardOrder { get; } = [];

    /// <summary>Kart sırası veya görünürlüğü değişince artar; kaydı ve çentiğin yeniden kurulmasını tetikler.</summary>
    [ObservableProperty]
    private int _homeCardOrderVersion;

    private List<HomeCard> _homeCards = [];

    private void LoadHomeCards(IEnumerable<HomeCard>? cards)
    {
        var normalized = HomeCardLayout.Normalize(cards);
        _homeCards = [.. normalized];
        HomeCardOrder.Clear();
        foreach (var card in _homeCards)
            HomeCardOrder.Add(new HomeCardOrderItem(card, HomeCardOrderItem.LabelOf(card), isEnabled: true, OnHomeCardChanged));
        foreach (var card in Enum.GetValues<HomeCard>())
        {
            if (!_homeCards.Contains(card))
                HomeCardOrder.Add(new HomeCardOrderItem(card, HomeCardOrderItem.LabelOf(card), isEnabled: false, OnHomeCardChanged));
        }
    }

    private void OnHomeCardChanged()
    {
        _homeCards = HomeCardOrder.Where(x => x.IsEnabled).Select(x => x.Card).ToList();
        HomeCardOrderVersion++;
    }

    [RelayCommand]
    private void MoveHomeCardUp(HomeCard card) => MoveHomeCard(card, -1);

    [RelayCommand]
    private void MoveHomeCardDown(HomeCard card) => MoveHomeCard(card, 1);

    private void MoveHomeCard(HomeCard card, int step)
    {
        var item = HomeCardOrder.FirstOrDefault(x => x.Card == card);
        if (item is null) return;
        var index = HomeCardOrder.IndexOf(item);
        var targetIndex = index + step;
        if (targetIndex < 0 || targetIndex >= HomeCardOrder.Count) return;

        HomeCardOrder.Move(index, targetIndex);
        _homeCards = HomeCardOrder.Where(x => x.IsEnabled).Select(x => x.Card).ToList();
        HomeCardOrderVersion++;
    }

    // --- DOCK ---
    [ObservableProperty]
    private bool _dockEnabled = true;

    [ObservableProperty]
    private DockStyleMode _dockStyle = DockStyleMode.FloatingCapsule;

    [ObservableProperty]
    private DockEdge _dockEdge = DockEdge.Bottom;

    [ObservableProperty]
    private int _dockLengthPercent = DockLayoutLimits.DefaultLengthPercent;

    [ObservableProperty]
    private double _dockEdgeOffsetDip = DockLayoutLimits.DefaultEdgeOffsetDip;

    [ObservableProperty]
    private double _dockInnerPaddingDip = DockLayoutLimits.DefaultInnerPaddingDip;

    [ObservableProperty]
    private double _dockIconSpacingDip = DockLayoutLimits.DefaultIconSpacingDip;

    [ObservableProperty]
    private DockIconAlignment _dockIconAlignment = DockIconAlignment.Center;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DockTaskbarAutoHide))]
    private DockProximityMode _dockProximity = DockProximityMode.ReserveSpace;

    /// <summary>
    /// Windows 11 "Görev çubuğunu otomatik olarak gizle" (tam genişlik): yakınlık ayarının Windows karşılığı (Yer ayır ↔ Hep gizli).
    /// Ayrı bir anahtar yoktur; açıkken Hep gizli, kapalıyken Yer ayır yazılır.
    /// </summary>
    public bool DockTaskbarAutoHide
    {
        get => DockProximityMapping.Effective(DockStyle, DockProximity) == DockProximityMode.AlwaysHidden;
        set => DockProximity = value ? DockProximityMode.AlwaysHidden : DockProximityMode.ReserveSpace;
    }

    // ---- Windows 11 "Görev çubuğu davranışları/öğeleri" (yalnız tam genişlik; Core/Dock/DockSettingsMatrix) ----
    [ObservableProperty]
    private TaskbarSearchMode _dockTaskbarSearch = TaskbarSearchMode.Box;

    [ObservableProperty]
    private bool _dockTaskbarShowTaskView = true;

    [ObservableProperty]
    private bool _dockTaskbarShowWidgets = true;

    [ObservableProperty]
    private bool _dockTaskbarShowFlashing = true;

    [ObservableProperty]
    private bool _dockTaskbarClockSeconds;

    [ObservableProperty]
    private bool _dockTaskbarShowDesktopCorner = true;

    // Tam genişlikte Aşağı yapış / Çekil / Hep havada sunulmaz; çalışma anı geçerli karşılığını kullanır (DockProximityMapping)
    // ve satır yalnız "otomatik gizle" anahtarını gösterir. Kapsüldeki seçim yazılı kalır: kapsüle dönünce aynen geri gelir
    // (eskiden eşlenmiş değer kalıcı yazılıyordu; "Çekil" → tam genişlik → kapsül "Hep gizli" bırakıp dock'u gizliyordu).
    partial void OnDockStyleChanged(DockStyleMode value)
    {
        OnPropertyChanged(nameof(DockIsFullWidth));
        OnPropertyChanged(nameof(DockTaskbarAutoHide));
        OnPropertyChanged(nameof(DockScope));
    }

    partial void OnDockEdgeChanged(DockEdge value) => OnPropertyChanged(nameof(DockScope));

    partial void OnDockGraphiteDesignChanged(bool value) => OnPropertyChanged(nameof(DockScope));

    /// <summary>Seçili dock stili tam genişlik (ayar satırları buna göre gizlenir; Core: DockSettingsMatrix).</summary>
    public bool DockIsFullWidth => DockStyle == DockStyleMode.FullWidth;

    /// <summary>
    /// Ayar satırlarının görünürlüğü için seçili stil, kenar ve 0.3 dock bayrağı (<see cref="DockScopeVisibilityConverter"/>,
    /// Core: <see cref="DockSettingsMatrix.IsApplicable(string, DockSettings)"/>): Grafit'in kendi çizdiği ve sistem alanı
    /// olmayan tam genişlikte etkisiz satırlar da gizlenir.
    /// </summary>
    public DockSettings DockScope => new() { Style = DockStyle, Edge = DockEdge, GraphiteDesign = DockGraphiteDesign };

    [ObservableProperty]
    private bool _dockHideInFullscreen = true;

    [ObservableProperty]
    private bool _dockEdgeReveal = true;

    [ObservableProperty]
    private int _dockDodgeDelayMs = 150;

    [ObservableProperty]
    private double _dockIconSize = 28.0;

    [ObservableProperty]
    private bool _dockHoverMagnify = true;

    /// <summary>0.3 Grafit Ada dock görünümü (önizleme, varsayılan kapalı).</summary>
    [ObservableProperty]
    private bool _dockGraphiteDesign;

    /// <summary>Grafit'te "Grup karoları" (açık D2, kapalı D1 tek ada).</summary>
    [ObservableProperty]
    private bool _dockGraphiteTiles = true;

    [ObservableProperty]
    private DockIndicatorStyle _dockIndicatorStyle;

    [ObservableProperty]
    private DockLeftClickAction _dockLeftClickAction = DockLeftClickAction.MinimizeIfActive;

    [ObservableProperty]
    private DockGroupingMode _dockGroupingMode = DockGroupingMode.Always;

    [ObservableProperty]
    private DockLabelMode _dockLabelMode = DockLabelMode.Never;

    [ObservableProperty]
    private DockWindowMonitorScope _dockWindowMonitorScope = DockWindowMonitorScope.AllMonitors;

    [ObservableProperty]
    private bool _dockShowBadges = true;

    [ObservableProperty]
    private DockColorSource _dockIndicatorColor = DockColorSource.Accent;

    [ObservableProperty]
    private string _dockIndicatorCustomColor = "";

    [ObservableProperty]
    private bool _dockIndicatorOnePerWindow;

    [ObservableProperty]
    private DockBadgeStyle _dockBadgeStyle = DockBadgeStyle.Number;

    [ObservableProperty]
    private DockBadgeCorner _dockBadgeCorner = DockBadgeCorner.TopRight;

    [ObservableProperty]
    private DockColorSource _dockBadgeColor = DockColorSource.Accent;

    [ObservableProperty]
    private string _dockBadgeCustomColor = "";

    [ObservableProperty]
    private DockRevealTrigger _dockRevealTrigger = DockRevealTrigger.EdgeHold;

    [ObservableProperty]
    private int _dockRevealDelayMs = (int)EdgeRevealTracker.DefaultDelay.TotalMilliseconds;

    [ObservableProperty]
    private bool _dockHiddenEdgeLine;

    [ObservableProperty]
    private bool _dockShowStartButton = true;

    [ObservableProperty]
    private DockStartIcon _dockStartIcon = DockStartIcon.Koy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartIconFileName))]
    private string _dockStartIconPath = "";

    /// <summary>Özel simge satırında gösterilen dosya adı; seçilmemişse "görsel seçilmedi".</summary>
    public string StartIconFileName => string.IsNullOrWhiteSpace(DockStartIconPath)
        ? Strings.Get("DockStartIconNoFile")
        : System.IO.Path.GetFileName(DockStartIconPath);

    /// <summary>
    /// "Özel" seçilince ya da "Görsel seç" düğmesine basılınca çalışır. Yalnız kullanıcı tıklamasından çağrılır:
    /// ayar yüklenirken (özellik değişimi) dosya penceresi açılmasın diye bir özellik değişim kancasına bağlanmaz.
    /// </summary>
    [RelayCommand]
    public void PickStartIcon()
    {
        if (_isLoading)
            return;

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Strings.Get("DockStartIconPickTitle"),
            Filter = Strings.Get("DockStartIconPickFilter"),
            CheckFileExists = true
        };

        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        var accepted = owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();

        if (accepted == true && DockStartIconResolver.IsSupportedFile(dialog.FileName))
        {
            // Önce yol, sonra tür: tek geçerli durum olarak kaydedilir.
            DockStartIconPath = dialog.FileName;
            DockStartIcon = DockStartIcon.Custom;
        }
        else if (DockStartIconResolver.Resolve(DockStartIcon.Custom, DockStartIconPath).Kind != DockStartIcon.Custom)
        {
            // İptal edildi ve elde geçerli dosya yok: "Özel" boş kalmasın, varsayılana dön.
            DockStartIcon = DockStartIcon.Koy;
        }
    }

    // --- SİMGE PAKETİ (Görünüm sayfası; etkisi dock uygulama simgelerinde) ---
    [ObservableProperty]
    private IconPack _iconPack = IconPack.Builtin;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IconPackFolderName))]
    private string _iconPackFolder = "";

    /// <summary>Paket satırında gösterilen klasör adı; seçilmemişse "klasör seçilmedi".</summary>
    public string IconPackFolderName => string.IsNullOrWhiteSpace(IconPackFolder)
        ? Strings.Get("IconPackFolderNone")
        : System.IO.Path.GetFileName(IconPackFolder.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : IconPackFolder;

    /// <summary>
    /// "Klasör" seçilince ya da "Klasör seç" düğmesine basılınca çalışır. Yalnız kullanıcı tıklamasından çağrılır
    /// (ayar yüklenirken dosya penceresi açılmasın). Güvenli olmayan klasör (ağ yolu vb.) kabul edilmez.
    /// </summary>
    [RelayCommand]
    public void PickIconPackFolder()
    {
        if (_isLoading)
            return;

        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Strings.Get("IconPackFolderPickTitle") };
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        var accepted = owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();

        if (accepted == true && IconPackFiles.IsSafeFolder(dialog.FolderName))
        {
            // Önce klasör, sonra tür: tek geçerli durum olarak kaydedilir.
            IconPackFolder = dialog.FolderName;
            IconPack = IconPack.Folder;
        }
        else if (!IconPackFiles.IsSafeFolder(IconPackFolder))
        {
            // İptal edildi ve elde geçerli klasör yok: "Klasör" boş kalmasın, yerleşiğe dön.
            IconPack = IconPack.Builtin;
        }
    }

    [ObservableProperty]
    private bool _dockShowFolders = true;

    [ObservableProperty]
    private bool _dockShowRecents = true;

    [ObservableProperty]
    private bool _dockShowTray = true;

    [ObservableProperty]
    private bool _dockSmallTray = true;

    [ObservableProperty]
    private bool _dockThumbnailPreview = true;

    [ObservableProperty]
    private int _dockThumbnailDelayMs = 400;

    // --- EKRANLAR ---
    [ObservableProperty]
    private bool _screen1Notch = true;

    [ObservableProperty]
    private bool _screen1Dock = true;

    [ObservableProperty]
    private bool _screen1WindowsOnly;

    [ObservableProperty]
    private int _newScreenDefault; // 0: Çentik ve dock, 1: Yalnız çentik, 2: Hiçbiri

    // --- GÖRÜNÜM ---
    [ObservableProperty]
    private AppTheme _theme = AppTheme.Dark;

    [ObservableProperty]
    private string _accentColor = "#3B82F6";

    [ObservableProperty]
    private bool _useWindowsAccent;

    [ObservableProperty]
    private MaterialLevel _material = MaterialLevel.Solid;

    /// <summary>Okunabilirlik koruması: açık duvar kağıdında saydam malzeme daha opak seviyeye çıkar.</summary>
    [ObservableProperty]
    private bool _materialReadabilityGuard = true;

    /// <summary>Açık çentik malzemeyi izlesin; kapalıysa açık çentik hep opak.</summary>
    [ObservableProperty]
    private bool _notchFollowsMaterial = true;

    [ObservableProperty]
    private double _cornerRadius = 12.0;

    /// <summary>0.3 Grafit Ada Koy penceresi (önizleme, varsayılan kapalı; KoyWindow.Graphite).</summary>
    [ObservableProperty]
    private bool _koyWindowGraphiteDesign;

    [ObservableProperty]
    private AnimationSpeed _animationSpeed = AnimationSpeed.Normal;

    [ObservableProperty]
    private bool _respectReduceMotion = true;

    // Animasyon başına anahtarlar (issue #79). Rozet zıplaması anahtarı arayüzde yok: dock rozetinde henüz animasyon yok.
    [ObservableProperty]
    private bool _motionNotchOpenClose = true;

    [ObservableProperty]
    private bool _motionTabTransitions = true;

    [ObservableProperty]
    private bool _motionOsd = true;

    [ObservableProperty]
    private bool _motionDockMagnify = true;

    [ObservableProperty]
    private bool _motionFolderPanel = true;

    /// <summary>
    /// Anahtarlar etkili mi: genel animasyon "Kapalı" ya da Windows "animasyonları azalt" (uy açıkken) varsa hepsi
    /// etkisizdir (MotionPolicy.ScaleFor). Pil tasarrufu anlık durum olduğu için burada sayılmaz.
    /// </summary>
    public bool MotionTogglesActive =>
        MotionPolicy.Scale(AnimationSpeed, RespectReduceMotion, SystemParameters.ClientAreaAnimation, batterySaverReduceMotion: false) > 0;

    public bool MotionTogglesInactive => !MotionTogglesActive;

    partial void OnAnimationSpeedChanged(AnimationSpeed value) => NotifyMotionTogglesActive();

    partial void OnRespectReduceMotionChanged(bool value) => NotifyMotionTogglesActive();

    private void NotifyMotionTogglesActive()
    {
        OnPropertyChanged(nameof(MotionTogglesActive));
        OnPropertyChanged(nameof(MotionTogglesInactive));
    }
    // --- SAAT VE BİRİMLER (issue #77) ---
    [ObservableProperty]
    private Koy.Core.Clock.ClockHourFormat _clockHourFormat = Koy.Core.Clock.ClockHourFormat.Auto;

    [ObservableProperty]
    private bool _clockShowSeconds;

    [ObservableProperty]
    private bool _clockShowDate;

    /// <summary>Boş: ikinci saat kapalı. Değer Windows saat dilimi kimliğidir (<see cref="SecondTimeZoneOptions"/>).</summary>
    [ObservableProperty]
    private string _clockSecondTimeZoneId = "";

    /// <summary>İkinci saat açılır listesi: "Yok" ve sistemdeki saat dilimleri. Liste ilk kullanımda bir kez okunur.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "XAML binding")]
    public IReadOnlyList<TimeZoneOption> SecondTimeZoneOptions => _secondTimeZoneOptions ??= BuildTimeZoneOptions();

    private static IReadOnlyList<TimeZoneOption>? _secondTimeZoneOptions;

    private static List<TimeZoneOption> BuildTimeZoneOptions()
    {
        var list = new List<TimeZoneOption> { new("", Koy.App.Resources.Strings.Get("ClockSecondTimeZoneNone")) };
        list.AddRange(TimeZoneInfo.GetSystemTimeZones().Select(z => new TimeZoneOption(z.Id, z.DisplayName)));
        return list;
    }

    [ObservableProperty]
    private bool _clockShowWeekNumber;

    [ObservableProperty]
    private Koy.Core.Clock.WeekStartSetting _clockFirstDayOfWeek = Koy.Core.Clock.WeekStartSetting.System;

    /// <summary>Kutudaki metin; geçersizse kaydedilmez, eski değer kalır (bkz. <see cref="ClockCustomDateFormatInvalid"/>).</summary>
    [ObservableProperty]
    private string _clockCustomDateFormat = "";

    [ObservableProperty]
    private bool _clockCustomDateFormatInvalid;

    partial void OnClockCustomDateFormatChanged(string value) =>
        ClockCustomDateFormatInvalid = !string.IsNullOrWhiteSpace(value) && !Koy.Core.Clock.ClockFormatPolicy.IsValidCustomDateFormat(value);

    [ObservableProperty]
    private Koy.Core.Units.TemperatureUnit _temperatureUnit = Koy.Core.Units.TemperatureUnit.Celsius;

    [ObservableProperty]
    private Koy.Core.Units.WindSpeedUnit _windSpeedUnit = Koy.Core.Units.WindSpeedUnit.KilometersPerHour;

    [ObservableProperty]
    private Koy.Core.Units.NetworkSpeedUnit _networkSpeedUnit = Koy.Core.Units.NetworkSpeedUnit.Bytes;

    // --- YAZI VE KOY ÖLÇEĞİ (issue #71) ---
    /// <summary>Arayüz yazı tipi; boş = Koy varsayılanı.</summary>
    [ObservableProperty]
    private string _uiFontFamily = "";

    /// <summary>Saat yazı tipi; boş = arayüz yazı tipi.</summary>
    [ObservableProperty]
    private string _clockFontFamily = "";

    [ObservableProperty]
    private double _baseFontSize = FontScalePolicy.DefaultBaseFontSize;

    [ObservableProperty]
    private int _uiFontWeight = FontScalePolicy.DefaultFontWeight;

    [ObservableProperty]
    private int _uiScalePercent = FontScalePolicy.DefaultUiScale;

    public IReadOnlyList<double> BaseFontSizeOptions { get; } = [10, 11, 12, 13, 14, 15, 16, 17, 18];

    public IReadOnlyList<int> UiScaleOptions { get; } = [80, 90, 100, 110, 120, 130, 140, 150];

    private IReadOnlyList<FontOption>? _fontOptions;

    /// <summary>Yazı tipi listesi: önce "Varsayılan", sonra yüklü yazı tipleri. Yalnız liste ilk istendiğinde taranır.</summary>
    public IReadOnlyList<FontOption> FontOptions => _fontOptions ??=
        [new FontOption("", Strings.Get("FontDefault"), new System.Windows.Media.FontFamily(FontScalePolicy.DefaultFontFamily)),
         .. ThemeManager.InstalledFonts().Select(f => new FontOption(f, f, new System.Windows.Media.FontFamily(f)))];

    // Kullanıcı stil dosyası (user-theme.json): anahtar, durum satırı ve tanı listesi. Mantık Core'da
    // (UserStyleParser) ve ThemeManager'da; burada yalnız bağlanır.
    [ObservableProperty]
    private bool _userStyleOverridesEnabled;

    [ObservableProperty]
    private string _userStyleStatusText = "";

    public ObservableCollection<string> UserStyleDiagnostics { get; } = [];

    // --- KISAYOLLAR ---
    [ObservableProperty]
    private WheelAction _wheelAction;

    [ObservableProperty]
    private MiddleClickAction _middleClickAction;

    // --- PERFORMANS ---
    [ObservableProperty]
    private double _memoryUsageMb;

    [ObservableProperty]
    private string _memoryUsageText = "–";

    [ObservableProperty]
    private double _memoryPct;

    /// <summary>0: hedef içinde, 1: hedef aşıldı ama kabul sınırı içinde, 2: 200 MB kabul sınırı aşıldı.</summary>
    [ObservableProperty]
    private int _memoryLevel;

    [ObservableProperty]
    private bool _batterySaverReduceMotion = true;

    [ObservableProperty]
    private WeatherRefreshInterval _weatherRefreshInterval = WeatherRefreshInterval.Every30Minutes;

    [ObservableProperty]
    private int _pomodoroWorkMinutes = 25;

    [ObservableProperty]
    private int _pomodoroShortBreakMinutes = 5;

    [ObservableProperty]
    private int _pomodoroLongBreakMinutes = 15;

    [ObservableProperty]
    private bool _keepAwakeDuringFocus;

    /// <summary>Pomodoro süre seçenekleri (dakika). Ayar dosyasına elle yazılan başka değerler de çalışır.</summary>
    public int[] PomodoroWorkOptions { get; } = [15, 20, 25, 30, 45, 50, 60];
    public int[] PomodoroShortBreakOptions { get; } = [3, 5, 10, 15];
    public int[] PomodoroLongBreakOptions { get; } = [10, 15, 20, 30];

    // --- SESLİ KOMUT VE HARNESS ---
    [ObservableProperty]
    private string _voiceHarness = "Claude";

    [ObservableProperty]
    private string _voiceClaudePermission = "Default";

    [ObservableProperty]
    private string _voiceModel = "default";

    [ObservableProperty]
    private string _voiceCustomCommand = "";

    [ObservableProperty]
    private string _voiceWorkingDirectory = "";


    [ObservableProperty]
    private int _voiceTimeoutSeconds = 60;

    public string[] VoiceHarnessOptions { get; } = ["Claude", "Codex", "Agy", "Custom"];

    // --- GÜNCELLEME VE NELER GELDİ ---
    [ObservableProperty]
    private bool _hasAvailableUpdate;

    [ObservableProperty]
    private string _availableVersionText = "";

    [ObservableProperty]
    private bool _isUpdateOverlayOpen;

    [ObservableProperty]
    private bool _isDownloadingUpdate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadProgressText))]
    private int _downloadProgress;

    /// <summary>İndirme başarısız olunca güncelleme penceresinde görünen ileti; boşsa satır gizlenir.</summary>
    [ObservableProperty]
    private string _updateErrorText = "";

    public string DownloadProgressText => string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Get("UpdateDownloading"), DownloadProgress);

    [ObservableProperty]
    private string _updateModalTitleText = "";

    [ObservableProperty]
    private string _updateModalIntroText = "";

    public ObservableCollection<string> UpdateHighlights { get; } = [];

    [ObservableProperty]
    private bool _isWhatsNewOverlayOpen;

    [ObservableProperty]
    private string _whatsNewTitleText = "";

    public ObservableCollection<string> WhatsNewHighlights { get; } = [];
    public ObservableCollection<ReleaseSection> WhatsNewSections { get; } = [];

    // --- HAKKINDA ---
    /// <summary>Çalışan derlemenin sürümü (AssemblyInformationalVersion; "+commit" eki atılır).</summary>
    public string AppVersion { get; } = AppInfo.Version;

    /// <summary>Hakkında kimlik kartı: sürüm, lisans ve güncelleme durumu (denetim yapılmadıysa "güncel" denmez).</summary>
    public string AboutStatusText
    {
        get
        {
            var line = string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Get("AboutVersionLine"), AppVersion);
            var state = IsCheckingUpdates ? Strings.Get("UpdateChecking") : UpdateStatus.LastResult switch
            {
                UpdateCheckResult.UpToDate => Strings.Get("UpdateStateUpToDate"),
                UpdateCheckResult.UpdateReady => Strings.Get("UpdateStateReady"),
                UpdateCheckResult.UpdateAvailable => string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Get("UpdateAvailableBadge"), UpdateStatus.AvailableVersion ?? ""),
                UpdateCheckResult.Failed => Strings.Get("UpdateStateFailed"),
                _ => Strings.Get("UpdateStateUnknown")
            };
            return $"{line} · {state}";
        }
    }

    public event Action? SettingsSaved;

    private bool _isLoading;

    public KoyWindowViewModel(SettingsStore? store = null, ExtensionStoreViewModel? extensions = null)
    {
        _store = store ?? new SettingsStore(SettingsStore.DefaultPath);
        Shortcuts = new ShortcutsViewModel(_store);
        Profiles = new ProfilesViewModel(ProfileService.Instance);
        ProfileService.Instance.Applied += OnProfileApplied;
        ProfileService.Instance.SettingsCommitted += OnSettingsCommitted;
        Extensions = extensions ?? ExtensionStoreViewModel.CreateDefault();
        Extensions.ProfilesChanged += Profiles.Refresh;
        HotCorners = new HotCornersViewModel(_store);
        Rules = new RulesViewModel(ProfileService.Instance, Koy.App.Features.Rules.ContextRuleService.Instance);
        Profiles.ListChanged += Rules.Refresh;
        Displays = new DisplaysViewModel(_store);
        Weather = new WeatherLocationViewModel(_store);
        CalendarAccounts = new CalendarAccountsViewModel();
        ThemeManager.UserStyleApplied += RefreshUserStyle;
        SettingsSaveFailed = SettingsStore.IsSaveFailing;
        SettingsStore.SaveFailed += OnStoreSaveFailed;
        SettingsStore.SaveRecovered += OnStoreSaveRecovered;
        LoadFromSettings();
        // Yüklemeden sonra: önce olursa ve bir özellik kaydı tetiklerse yüklenmemiş başlangıç değerleri diske yazılır.
        UpdateStatus.Changed += OnUpdateStatusChanged;
        OnUpdateStatusChanged();
        NotchFeature.NotificationAccessChanged += OnNotificationAccessChanged;
        NotchFeature.LyricsEnabledSaved += OnLyricsEnabledSaved;
        RefreshNotificationPermission();
    }

    // Profil (bu pencereden ya da bir kuraldan) uygulandı: değerler diskteki yeni ayarlardan okunur, aksi halde bir
    // sonraki kayıt eski değerleri geri yazardı. Ayarlar sıfırlamasıyla aynı yenileme.
    private void OnProfileApplied(Koy.Core.Settings.Profiles.SavedProfile profile)
    {
        LoadFromSettings();
        SettingsSaved?.Invoke();
    }

    // Eklenti uygulandı / kaldırıldı: ayarı mağaza yazdı, değerler diskten okunur (aksi halde bir sonraki kayıt eskisini geri yazardı).
    private void OnSettingsCommitted()
    {
        LoadFromSettings();
        SettingsSaved?.Invoke();
    }

    /// <summary>"Mağazadan daha fazla al…" bağlantısı: Eklentiler sayfasını verilen kategoriyle açar (Theme, IconPack, Background, Profile).</summary>
    [RelayCommand]
    private void OpenStore(string? category)
    {
        Extensions.ShowCategory(category);
        SelectPage(ExtensionsPageIndex);
    }

    // Çentikteki Sözler düğmesi ayarı kendisi yazdı: yalnız gösterilen değer ve yerel kopya güncellenir (kayıt ve çentik yeniden kurulumu yok).
    private void OnLyricsEnabledSaved(bool enabled)
    {
        _isLoading = true;
        try
        {
            MusicLyricsEnabled = enabled;
            if (_lastKnown is not null)
                _lastKnown = _lastKnown with { Music = _lastKnown.Music with { LyricsEnabled = enabled } };
        }
        finally
        {
            _isLoading = false;
        }
        SettingsSaved?.Invoke();
    }

    partial void OnNotchShowNotificationsChanged(bool value) => RefreshNotificationPermission();

    // İzin sonucu çentik özelliği istek yaptıktan sonra gelir (arka plan iş parçacığı olabilir).
    private void OnNotificationAccessChanged() =>
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(RefreshNotificationPermission);

    private void RefreshNotificationPermission() =>
        NotificationsPermissionMissing = NotchShowNotifications &&
            WinRtNotificationListener.GetAccessStatus() is NotificationAccessStatus.Denied or NotificationAccessStatus.Unavailable;

    private void OnUpdateStatusChanged()
    {
        HasAvailableUpdate = UpdateStatus.HasAvailableUpdate;
        AvailableVersionText = UpdateStatus.AvailableVersion is { } v
            ? string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Get("UpdateAvailableBadge"), v)
            : string.Empty;
        OnPropertyChanged(nameof(LastCheckText));
        OnPropertyChanged(nameof(AboutStatusText));
    }

    public void LoadFromSettings()
    {
        _isLoading = true;
        try
        {
            var s = _store.Load();
            _lastKnown = s;

            RunAtStartup = StartupService.IsEnabled;
            _lastSavedRunAtStartup = RunAtStartup;
            HideWindowsTaskbar = s.Dock.HideWindowsTaskbar;
            Language = s.General.Language;
            AutoCheckUpdates = s.General.AutoCheckUpdates;
            AutoInstallUpdates = s.General.AutoInstallUpdates;
            UpdateChannel = s.General.UpdateChannel;
            DeveloperMode = s.General.DeveloperMode;

            NotchEnabled = s.Notch.Enabled;
            NotchVisibility = s.Notch.Visibility;
            DockEnabled = s.Dock.Enabled;
            DockStyle = s.Dock.Style;
            DockEdge = Enum.IsDefined(s.Dock.Edge) ? s.Dock.Edge : DockEdge.Bottom;
            DockLengthPercent = DockLayoutLimits.ClampLengthPercent(s.Dock.LengthPercent);
            DockEdgeOffsetDip = DockLayoutLimits.ClampEdgeOffsetDip(s.Dock.EdgeOffsetDip);
            DockInnerPaddingDip = DockLayoutLimits.ClampInnerPaddingDip(s.Dock.InnerPaddingDip);
            DockIconSpacingDip = DockLayoutLimits.ClampIconSpacingDip(s.Dock.IconSpacingDip);
            DockIconAlignment = s.Dock.IconAlignment;
            DockTaskbarSearch = s.Dock.TaskbarSearch;
            DockTaskbarShowTaskView = s.Dock.TaskbarShowTaskView;
            DockTaskbarShowWidgets = s.Dock.TaskbarShowWidgets;
            DockTaskbarShowFlashing = s.Dock.TaskbarShowFlashing;
            DockTaskbarClockSeconds = s.Dock.TaskbarClockSeconds;
            DockTaskbarShowDesktopCorner = s.Dock.TaskbarShowDesktopCorner;
            DockProximity = s.Dock.Proximity;
            DockHideInFullscreen = s.Dock.HideInFullscreen;
            DockEdgeReveal = s.Dock.EdgeReveal;
            DockHoverMagnify = s.Dock.HoverMagnify;
            DockGraphiteDesign = s.Dock.GraphiteDesign;
            DockGraphiteTiles = s.Dock.GraphiteTiles;
            DockShowStartButton = s.Dock.ShowStartButton;
            DockStartIcon = s.Dock.StartIcon;
            DockStartIconPath = s.Dock.StartIconPath ?? "";
            DockShowFolders = s.Dock.ShowFolders;
            DockShowRecents = s.Dock.ShowRecents;
            DockShowTray = s.Dock.ShowTray;
            DockSmallTray = s.Dock.SmallTray;
            DockShowBadges = s.Dock.ShowBadges;
            DockThumbnailPreview = s.Dock.ThumbnailPreview;
            DockThumbnailDelayMs = s.Dock.ThumbnailDelayMs;
            DockDodgeDelayMs = s.Dock.DodgeDelayMs;
            DockIconSize = s.Dock.IconSize > 0 ? s.Dock.IconSize : 28.0;
            DockIndicatorStyle = s.Dock.IndicatorStyle;
            DockIndicatorColor = s.Dock.IndicatorColor;
            DockIndicatorCustomColor = s.Dock.IndicatorCustomColor ?? "";
            DockIndicatorOnePerWindow = s.Dock.IndicatorOnePerWindow;
            DockBadgeStyle = s.Dock.BadgeStyle;
            DockBadgeCorner = s.Dock.BadgeCorner;
            DockBadgeColor = s.Dock.BadgeColor;
            DockBadgeCustomColor = s.Dock.BadgeCustomColor ?? "";
            DockRevealTrigger = s.Dock.RevealTrigger;
            DockRevealDelayMs = s.Dock.RevealDelayMs;
            DockHiddenEdgeLine = s.Dock.HiddenEdgeLine;
            DockNewTrayIconVisibility = s.Dock.NewTrayIconVisibility == Koy.Core.Tray.TrayIconVisibility.Hidden
                ? Koy.Core.Tray.TrayIconVisibility.Hidden
                : Koy.Core.Tray.TrayIconVisibility.Overflow;
            LoadTrayApps(s.Dock);
            DockLeftClickAction = s.Dock.LeftClickAction;
            DockGroupingMode = s.Dock.GroupingMode;
            DockLabelMode = s.Dock.LabelMode;
            DockWindowMonitorScope = s.Dock.WindowMonitorScope;

            NotchHideInFullscreen = s.Notch.HideInFullscreen;
            NotchEdgeLine = s.Notch.EdgeLine;
            NotchEdgeLineColor = s.Notch.EdgeLineColor;
            NotchEdgeLineThickness = Koy.Core.Notch.NotchEdgeLine.ClampThickness(s.Notch.EdgeLineThickness);
            ShowVolumeOsd = s.Notch.ShowVolumeOsd;
            ShowBrightnessOsd = s.Notch.ShowBrightnessOsd;
            ShowPrivacyIndicator = s.Notch.ShowPrivacyIndicator;
            NotchShowNotifications = s.Notch.ShowNotifications;
            NotchNotificationsHideBody = s.Notch.NotificationsHideBody;
            NotchShowScreenshotCard = s.Notch.ShowScreenshotCard;
            MusicShowWaveform = s.Music.ShowWaveform;
            MusicCardStyle = s.Music.CardStyle;
            MusicLyricsEnabled = s.Music.LyricsEnabled;
            VisualizerStyle = s.Music.VisualizerStyle;
            VisualizerColorSource = s.Music.VisualizerColorSource;
            VisualizerBarCount = NotchVisualizer.ClampBarCount(s.Music.VisualizerBarCount);
            LiveBackgroundTarget = s.Notch.LiveBackgroundTarget;
            LiveBackgroundSource = s.Notch.LiveBackgroundSource;
            LiveBackgroundPreset = LiveBackgroundPresets.Find(s.Notch.LiveBackgroundPreset).Id;
            LiveBackgroundFilePath = s.Notch.LiveBackgroundFilePath ?? "";
            LiveBackgroundScrimPercent = LiveBackgroundLimits.ClampScrimPercent(s.Notch.LiveBackgroundScrimPercent);
            NotchCollapsedBackground = s.Notch.CollapsedBackground;
            IdleDisplayMode = s.Notch.IdleDisplay;
            NotchStyle = s.Notch.Style;
            NotchGraphiteDesign = s.Notch.GraphiteDesign;
            NotchOpenBehavior = s.Notch.OpenBehavior;
            NotchOpenDelayMs = NearestDelay(s.Notch.OpenDelayMs);
            NotchCloseDelayMs = NearestDelay(s.Notch.CloseDelayMs);
            NotchTabBarStyle = s.Notch.TabBarStyle;
            LoadTabOrder(s.Notch.PanelOrder);
            LoadHomeCards(s.Notch.HomeCards);

            // Eski sürümlerin karışık değerleri ("Koyu", 18 vb.) seçenek değerlerine indirilir.
            Theme = s.Appearance.Theme;
            AccentColor = s.Appearance.AccentColor ?? AccentPalette.DefaultHex;
            UseWindowsAccent = s.Appearance.UseWindowsAccent;
            Material = s.Appearance.Material;
            MaterialReadabilityGuard = s.Appearance.MaterialReadabilityGuard;
            NotchFollowsMaterial = s.Notch.FollowsMaterial;
            CornerRadius = CornerSetting.ToStored(CornerSetting.Resolve(s.Appearance.CornerRadius));
            IconPack = s.Appearance.IconPack;
            IconPackFolder = s.Appearance.IconPackFolder ?? "";
            AnimationSpeed = s.Appearance.AnimationSpeed;
            RespectReduceMotion = s.Appearance.RespectReduceMotion;
            BatterySaverReduceMotion = s.Appearance.BatterySaverReduceMotion;
            var motion = s.Appearance.Motion ?? new MotionSettings();
            MotionNotchOpenClose = motion.NotchOpenClose;
            MotionTabTransitions = motion.TabTransitions;
            MotionOsd = motion.Osd;
            MotionDockMagnify = motion.DockMagnify;
            MotionFolderPanel = motion.FolderPanel;
            ClockHourFormat = s.Notch.ClockHourFormat;
            ClockShowSeconds = s.Notch.ClockShowSeconds;
            ClockShowWeekNumber = s.Notch.ClockShowWeekNumber;
            ClockShowDate = s.Notch.ClockShowDate;
            ClockSecondTimeZoneId = s.Notch.ClockSecondTimeZoneId ?? "";
            ClockFirstDayOfWeek = s.Notch.ClockFirstDayOfWeek;
            ClockCustomDateFormat = s.Notch.ClockCustomDateFormat ?? "";
            TemperatureUnit = s.General.TemperatureUnit;
            WindSpeedUnit = s.General.WindSpeedUnit;
            NetworkSpeedUnit = s.General.NetworkSpeedUnit;
            UiFontFamily = s.Appearance.FontFamily ?? "";
            ClockFontFamily = s.Appearance.ClockFontFamily ?? "";
            BaseFontSize = FontScalePolicy.ClampBaseFontSize(s.Appearance.BaseFontSize);
            UiFontWeight = FontScalePolicy.ClampFontWeight(s.Appearance.FontWeight);
            UiScalePercent = FontScalePolicy.ClampUiScale(s.Appearance.UiScalePercent);
            WeatherRefreshInterval = s.Weather.RefreshInterval;
            PomodoroWorkMinutes = s.Focus.PomodoroWorkMinutes;
            PomodoroShortBreakMinutes = s.Focus.PomodoroShortBreakMinutes;
            PomodoroLongBreakMinutes = s.Focus.PomodoroLongBreakMinutes;
            KeepAwakeDuringFocus = s.Focus.KeepAwakeDuringFocus;

            VoiceHarness = s.Voice.Harness.ToString();
            VoiceClaudePermission = s.Voice.ClaudePermission.ToString();
            VoiceModel = string.IsNullOrWhiteSpace(s.Voice.Model) ? "default" : s.Voice.Model;
            VoiceCustomCommand = s.Voice.CustomCommand;
            VoiceWorkingDirectory = s.Voice.WorkingDirectory;
            VoiceTimeoutSeconds = s.Voice.TimeoutSeconds;

            WheelAction = s.Notch.WheelAction;
            MiddleClickAction = s.Dock.MiddleClickAction;
            Shortcuts.Load(s);
            HotCorners.Load(s);
            Weather.Load(s);
            CalendarAccounts.Load();

            var panels = NotchPanels.ParseEnabled(s.Notch.EnabledPanels ?? ["home", "focus", "calendar", "shelf", "clipboard", "system", "controlcenter"]);
            PanelFocus = panels.Contains(NotchPanel.Focus);
            PanelShelf = panels.Contains(NotchPanel.Shelf);
            PanelCalendar = panels.Contains(NotchPanel.Calendar);
            PanelControlCenter = panels.Contains(NotchPanel.ControlCenter);
            PanelClipboard = panels.Contains(NotchPanel.Clipboard);
            PanelSystem = panels.Contains(NotchPanel.System);
            ClipboardHistoryEnabled = s.Clipboard.HistoryEnabled;
            SearchRetainPrior = s.Search.RetainPrior;
            SearchHistoryMode = s.Search.HistoryMode;
            LoadSearchSources(s.Search.DisabledSources);

            UserStyleOverridesEnabled = s.Appearance.UserStyleOverridesEnabled;
            KoyWindowGraphiteDesign = s.Appearance.GraphiteWindow;
            RefreshUserStyle();

            RefreshMemory();

        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>
    /// Dışarıdan (sağ alt menü veya kısayol) değiştirilen durumları ViewModel'e senkronize eder.
    /// <c>_isLoading = true</c> koruması sayesinde ayarları diske tekrar yazmaz ve döngüsel
    /// özellik tetiklemelerini engeller.
    /// </summary>
    public void SyncExternalState(bool? notchEnabled = null, bool? dockEnabled = null)
    {
        _isLoading = true;
        try
        {
            if (notchEnabled.HasValue)
                NotchEnabled = notchEnabled.Value;
            if (dockEnabled.HasValue)
                DockEnabled = dockEnabled.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>
    /// Diskteki güncel durumları okuyup <see cref="FeatureStateSyncPolicy.Reconcile"/> ile uzlaştırarak
    /// ViewModel'e aktarır. Kapanışta eski bellek durumunun diski ezmesini önlemek için kullanılır.
    /// </summary>
    public void SyncFromDisk()
    {
        var disk = _store.Load();
        var reconciled = FeatureStateSyncPolicy.Reconcile(disk, disk.Notch.Enabled, disk.Dock.Enabled);
        SyncExternalState(reconciled.Notch.Enabled, reconciled.Dock.Enabled);
    }

    public void RefreshMemory()
    {
        // Görev Yöneticisi'yle aynı sayı (özel çalışma kümesi); okunamazsa ayrılmış özel bellek, o da yoksa "–".
        long? bytes;
        try { bytes = Koy.Platform.Diagnostics.ProcessMemory.GetPrivateWorkingSetBytes() is > 0 and var ws ? ws : Process.GetCurrentProcess().PrivateMemorySize64; }
        catch { bytes = null; }
        (MemoryUsageMb, MemoryUsageText, MemoryPct, MemoryLevel) = Koy.Core.Diagnostics.MemoryGauge.For(bytes);
    }

    // --- TEPSİ SİMGELERİ (issue #77) ---
    /// <summary>Kaydı olmayan (yeni) tepsi simgelerinin yeri: Overflow = tepsi penceresinde görünür, Hidden = gizli.</summary>
    [ObservableProperty]
    private Koy.Core.Tray.TrayIconVisibility _dockNewTrayIconVisibility = Koy.Core.Tray.TrayIconVisibilityPolicy.DefaultNewIcon;

    /// <summary>Satırlardan biri değişince artar; "Dock" önekiyle kaydı ve dock'un yeniden kurulmasını tetikler.</summary>
    [ObservableProperty]
    private int _dockTrayAppsVersion;

    public System.Collections.ObjectModel.ObservableCollection<TrayAppVisibilityRow> TrayAppRows { get; } = [];

    public bool HasTrayAppRows => TrayAppRows.Count > 0;

    partial void OnDockNewTrayIconVisibilityChanged(Koy.Core.Tray.TrayIconVisibility value)
    {
        foreach (var row in TrayAppRows)
            row.FollowDefault(value != Koy.Core.Tray.TrayIconVisibility.Hidden);
    }

    // Kayıtlı "Shown" değerleri korunur: dock'ta satır içi gösterim gelince anlamı olacak, bugün tepsi penceresinde görünür.
    private ValueDictionary<Koy.Core.Tray.TrayIconVisibility> _savedTrayApps = new();

    private void LoadTrayApps(DockSettings dock)
    {
        _savedTrayApps = dock.TrayAppVisibility ?? new();
        TrayAppRows.Clear();
        foreach (var exe in Koy.Core.Tray.TrayIconVisibilityPolicy.SettingsApps(Koy.App.Features.Dock.Tray.TrayAppNames.Seen, _savedTrayApps.Keys))
        {
            var explicitRecord = _savedTrayApps.TryGetValue(exe, out var saved);
            var visibility = explicitRecord ? saved : dock.NewTrayIconVisibility;
            TrayAppRows.Add(new TrayAppVisibilityRow(exe, visibility != Koy.Core.Tray.TrayIconVisibility.Hidden, explicitRecord, () => DockTrayAppsVersion++));
        }

        OnPropertyChanged(nameof(HasTrayAppRows));
    }

    private ValueDictionary<Koy.Core.Tray.TrayIconVisibility> TrayAppsForSave()
    {
        var result = new ValueDictionary<Koy.Core.Tray.TrayIconVisibility>();
        foreach (var row in TrayAppRows.Where(r => r.IsExplicit))
        {
            result[row.ExeName] = !row.IsShown
                ? Koy.Core.Tray.TrayIconVisibility.Hidden
                : _savedTrayApps.TryGetValue(row.ExeName, out var saved) && saved == Koy.Core.Tray.TrayIconVisibility.Shown
                    ? Koy.Core.Tray.TrayIconVisibility.Shown
                    : Koy.Core.Tray.TrayIconVisibility.Overflow;
        }

        return result;
    }

    [ObservableProperty]
    private bool _searchRetainPrior = true;

    [ObservableProperty]
    private Koy.Core.Search.SearchHistoryMode _searchHistoryMode = Koy.Core.Search.SearchHistoryMode.Disabled;

    /// <summary>Kaynak anahtarlarından biri değişince artar; kaydı ve çentiğin yeniden kurulmasını tetikler.</summary>
    [ObservableProperty]
    private int _searchSourcesVersion;

    public System.Collections.ObjectModel.ObservableCollection<SearchSourceToggle> SearchSources { get; } = [];

    private void LoadSearchSources(IReadOnlyCollection<string> disabled)
    {
        SearchSources.Clear();
        foreach (var (id, nameKey) in Koy.App.Features.Search.SearchFactory.SourceCatalog)
            SearchSources.Add(new SearchSourceToggle(id, Koy.App.Resources.Strings.Get(nameKey), !disabled.Contains(id), () => SearchSourcesVersion++));
    }

    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    private void ClearSearchHistory() => Koy.App.Features.Search.SearchFactory.ClearHistory();

    [RelayCommand]
    public void SelectPage(int index)
    {
        SelectedPageIndex = index;
        if (index == 7) // Performans
        {
            RefreshMemory();
        }

        // Gelişmiş tablosu yalnız sayfası açıkken tutulur; başka sayfaya geçince bırakılır.
        RebuildAdvancedRows();
    }

    /// <summary>Çentik sayfasının Paneller alt sekmesi (sekme sırası ve Ana sayfa kartları).</summary>
    public const int NotchPanelsSubTab = 2;

    /// <summary>Ayar aramasından gidilen satırın ait olduğu alt sekmeyi etkinleştirir.</summary>
    public void SelectSubTab(int pageIndex, int subTabIndex)
    {
        switch (pageIndex)
        {
            case 0:
                GeneralSubTabIndex = subTabIndex;
                break;
            case 1:
                NotchSubTabIndex = subTabIndex;
                break;
            case 2:
                DockSubTabIndex = subTabIndex;
                break;
            case 4:
                AppearanceSubTabIndex = subTabIndex;
                break;
        }
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_isLoading) return;
        // Hangi özellik değişimi kaydedilir / tema ve özellikleri etkiler: açık kümeler Core'da (SettingsPropertyEffects).
        if (!SettingsPropertyEffects.IsSaved(e.PropertyName))
            return;

        SaveSettings();

        if (Application.Current is not App app)
            return;

        if (SettingsPropertyEffects.AppliesThemeTo(e.PropertyName))
        {
            // Animasyon anahtarları da buradan (Motion.Refresh) canlı uygulanır; çentik ve dock yeniden kurulmaz.
            // Yazı ve ölçek de kaynaklardan (DynamicResource) ve ThemeManager.Applied'dan canlı uygulanır.
            // Görünüm ayarları açık pencerelere anında yansır.
            ThemeManager.Apply(app, _store.Load());
        }

        if (e.PropertyName == nameof(NotchEnabled))
        {
            app.UpdateNotchState(NotchEnabled);
        }
        else if (e.PropertyName == nameof(DockEnabled))
        {
            app.UpdateDockState(DockEnabled);
        }
        else
        {
            // Özellikler ayarı kurulurken okur; seçenek değişince ilgili özellik yeni ayarla yeniden kurulur.
            if (SettingsPropertyEffects.RebuildsDock(e.PropertyName))
                app.ReloadDock();
            if (SettingsPropertyEffects.RebuildsNotchFor(e.PropertyName))
                app.ReloadNotch();
        }
    }

    partial void OnLanguageChanged(string value)
    {
        if (_isLoading) return;
        try
        {
            var culture = new System.Globalization.CultureInfo(value == "en" ? "en-US" : "tr-TR");
            System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
            System.Globalization.CultureInfo.CurrentUICulture = culture;
            System.Globalization.CultureInfo.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;
            Thread.CurrentThread.CurrentCulture = culture;
            Koy.App.Resources.Loc.Instance.Refresh();

            // Bu metinler Loc'a bağlı değil, burada hesaplanıyor; dil değişince kendileri haber vermeli.
            OnPropertyChanged(nameof(CheckButtonText));
            OnPropertyChanged(nameof(LastCheckText));
            OnPropertyChanged(nameof(AboutStatusText));
            OnPropertyChanged(nameof(UninstallRowDescription));
            OnPropertyChanged(nameof(DownloadProgressText));
            OnPropertyChanged(nameof(StartIconFileName));
            OnPropertyChanged(nameof(LiveBackgroundPresetOptions));
            Profiles.RefreshLanguage();
            Extensions.RefreshLanguage();
            Rules.Refresh();
            LoadHomeCards(_homeCards);
        }
        catch { }
    }

    [RelayCommand]
    public void SaveSettings()
    {
        // Kaldırma başladıysa ayar dosyası yeniden oluşmasın (pencereler kapanırken kaydetmeye çalışır).
        if (AppUninstaller.InProgress)
            return;

        // Yalnız başlangıç anahtarı gerçekten değiştiyse kayıt defterine yaz; ilgisiz ayar kayıtlarında dokunma.
        if (RunAtStartup != _lastSavedRunAtStartup)
        {
            if (StartupService.SetEnabled(RunAtStartup))
            {
                _lastSavedRunAtStartup = RunAtStartup;
            }
            else
            {
                _isLoading = true;
                try
                {
                    RunAtStartup = StartupService.IsEnabled;
                    _lastSavedRunAtStartup = RunAtStartup;
                }
                finally
                {
                    _isLoading = false;
                }
            }
        }

        // Ana her zaman açık; sekme sırası sabit (NotchPanels.Order), ayar yalnız hangilerinin açık olduğunu tutar.
        var enabledPanels = new List<string> { NotchPanels.ToKey(NotchPanel.Home) };
        if (PanelFocus) enabledPanels.Add(NotchPanels.ToKey(NotchPanel.Focus));
        if (PanelCalendar) enabledPanels.Add(NotchPanels.ToKey(NotchPanel.Calendar));
        if (PanelShelf) enabledPanels.Add(NotchPanels.ToKey(NotchPanel.Shelf));
        if (PanelClipboard) enabledPanels.Add(NotchPanels.ToKey(NotchPanel.Clipboard));
        if (PanelSystem) enabledPanels.Add(NotchPanels.ToKey(NotchPanel.System));
        if (PanelControlCenter) enabledPanels.Add(NotchPanels.ToKey(NotchPanel.ControlCenter));

        var current = _store.Load();
        var updated = current with
        {
            General = current.General with
            {
                Language = Language,
                AutoCheckUpdates = AutoCheckUpdates,
                AutoInstallUpdates = AutoInstallUpdates,
                UpdateChannel = UpdateChannel,
                TemperatureUnit = TemperatureUnit,
                WindSpeedUnit = WindSpeedUnit,
                NetworkSpeedUnit = NetworkSpeedUnit,
                DeveloperMode = DeveloperMode
            },
            Dock = current.Dock with
            {
                HideWindowsTaskbar = HideWindowsTaskbar,
                Enabled = DockEnabled,
                Style = DockStyle,
                Edge = DockEdge,
                LengthPercent = DockLayoutLimits.ClampLengthPercent(DockLengthPercent),
                EdgeOffsetDip = DockLayoutLimits.ClampEdgeOffsetDip(DockEdgeOffsetDip),
                InnerPaddingDip = DockLayoutLimits.ClampInnerPaddingDip(DockInnerPaddingDip),
                IconSpacingDip = DockLayoutLimits.ClampIconSpacingDip(DockIconSpacingDip),
                IconAlignment = DockIconAlignment,
                TaskbarSearch = DockTaskbarSearch,
                TaskbarShowTaskView = DockTaskbarShowTaskView,
                TaskbarShowWidgets = DockTaskbarShowWidgets,
                TaskbarShowFlashing = DockTaskbarShowFlashing,
                TaskbarClockSeconds = DockTaskbarClockSeconds,
                TaskbarShowDesktopCorner = DockTaskbarShowDesktopCorner,
                Proximity = DockProximity,
                HideInFullscreen = DockHideInFullscreen,
                EdgeReveal = DockEdgeReveal,
                HoverMagnify = DockHoverMagnify,
                GraphiteDesign = DockGraphiteDesign,
                GraphiteTiles = DockGraphiteTiles,
                ShowStartButton = DockShowStartButton,
                StartIcon = DockStartIcon,
                StartIconPath = DockStartIconPath,
                ShowFolders = DockShowFolders,
                ShowRecents = DockShowRecents,
                ShowTray = DockShowTray,
                SmallTray = DockSmallTray,
                ShowBadges = DockShowBadges,
                ThumbnailPreview = DockThumbnailPreview,
                ThumbnailDelayMs = DockThumbnailDelayMs,
                DodgeDelayMs = DockDodgeDelayMs,
                IconSize = DockIconSize,
                IndicatorStyle = DockIndicatorStyle,
                IndicatorColor = DockIndicatorColor,
                IndicatorCustomColor = DockIndicatorCustomColor,
                IndicatorOnePerWindow = DockIndicatorOnePerWindow,
                BadgeStyle = DockBadgeStyle,
                BadgeCorner = DockBadgeCorner,
                BadgeColor = DockBadgeColor,
                BadgeCustomColor = DockBadgeCustomColor,
                RevealTrigger = DockRevealTrigger,
                RevealDelayMs = DockRevealDelayMs,
                HiddenEdgeLine = DockHiddenEdgeLine,
                NewTrayIconVisibility = DockNewTrayIconVisibility,
                TrayAppVisibility = TrayAppsForSave(),
                LeftClickAction = DockLeftClickAction,
                GroupingMode = DockGroupingMode,
                LabelMode = DockLabelMode,
                WindowMonitorScope = DockWindowMonitorScope,
                MiddleClickAction = MiddleClickAction
            },
            Notch = current.Notch with
            {
                Enabled = NotchEnabled,
                Visibility = NotchVisibility,
                HideInFullscreen = NotchHideInFullscreen,
                EdgeLine = NotchEdgeLine,
                EdgeLineColor = NotchEdgeLineColor,
                EdgeLineThickness = Koy.Core.Notch.NotchEdgeLine.ClampThickness(NotchEdgeLineThickness),
                ShowVolumeOsd = ShowVolumeOsd,
                ShowBrightnessOsd = ShowBrightnessOsd,
                ShowPrivacyIndicator = ShowPrivacyIndicator,
                ShowNotifications = NotchShowNotifications,
                NotificationsHideBody = NotchNotificationsHideBody,
                ShowScreenshotCard = NotchShowScreenshotCard,
                IdleDisplay = IdleDisplayMode,
                Style = NotchStyle,
                GraphiteDesign = NotchGraphiteDesign,
                OpenBehavior = NotchOpenBehavior,
                OpenDelayMs = NotchOpenPolicy.ClampDelay(NotchOpenDelayMs),
                CloseDelayMs = NotchOpenPolicy.ClampDelay(NotchCloseDelayMs),
                TabBarStyle = NotchTabBarStyle,
                // Varsayılan sıra boş liste olarak kalır ("yalnız değişenler" onu değişmiş saymasın).
                PanelOrder = _panelOrder.SequenceEqual(NotchPanels.Order.Select(NotchPanels.ToKey)) ? [] : new ValueList<string>(_panelOrder),
                LiveBackgroundTarget = LiveBackgroundTarget,
                LiveBackgroundSource = LiveBackgroundSource,
                LiveBackgroundPreset = LiveBackgroundPreset,
                LiveBackgroundFilePath = LiveBackgroundFilePath,
                LiveBackgroundScrimPercent = LiveBackgroundScrimPercent,
                CollapsedBackground = NotchCollapsedBackground,
                FollowsMaterial = NotchFollowsMaterial,
                WheelAction = WheelAction,
                ClockHourFormat = ClockHourFormat,
                ClockShowSeconds = ClockShowSeconds,
                ClockShowWeekNumber = ClockShowWeekNumber,
                ClockShowDate = ClockShowDate,
                ClockSecondTimeZoneId = ClockSecondTimeZoneId ?? "",
                ClockFirstDayOfWeek = ClockFirstDayOfWeek,
                // Geçersiz özel biçim kaydedilmez; boş metin yerleşik biçime döner.
                ClockCustomDateFormat = string.IsNullOrWhiteSpace(ClockCustomDateFormat) ? ""
                    : ClockCustomDateFormatInvalid ? current.Notch.ClockCustomDateFormat : ClockCustomDateFormat,
                HomeCards = new ValueList<HomeCard>(_homeCards),
                EnabledPanels = new ValueList<string>(enabledPanels)
            },
            Music = current.Music with
            {
                ShowWaveform = MusicShowWaveform,
                CardStyle = MusicCardStyle,
                LyricsEnabled = MusicLyricsEnabled,
                VisualizerStyle = VisualizerStyle,
                VisualizerColorSource = VisualizerColorSource,
                VisualizerBarCount = NotchVisualizer.ClampBarCount(VisualizerBarCount)
            },
            Appearance = current.Appearance with
            {
                Theme = Theme,
                AccentColor = AccentColor,
                UseWindowsAccent = UseWindowsAccent,
                Material = Material,
                MaterialReadabilityGuard = MaterialReadabilityGuard,
                CornerRadius = CornerRadius,
                IconPack = IconPack,
                IconPackFolder = IconPackFolder,
                AnimationSpeed = AnimationSpeed,
                RespectReduceMotion = RespectReduceMotion,
                BatterySaverReduceMotion = BatterySaverReduceMotion,
                Motion = (current.Appearance.Motion ?? new MotionSettings()) with
                {
                    NotchOpenClose = MotionNotchOpenClose,
                    TabTransitions = MotionTabTransitions,
                    Osd = MotionOsd,
                    DockMagnify = MotionDockMagnify,
                    FolderPanel = MotionFolderPanel
                },
                FontFamily = UiFontFamily ?? "",
                ClockFontFamily = ClockFontFamily ?? "",
                BaseFontSize = FontScalePolicy.ClampBaseFontSize(BaseFontSize),
                FontWeight = FontScalePolicy.ClampFontWeight(UiFontWeight),
                UiScalePercent = FontScalePolicy.ClampUiScale(UiScalePercent),
                UserStyleOverridesEnabled = UserStyleOverridesEnabled,
                GraphiteWindow = KoyWindowGraphiteDesign
            },
            Weather = current.Weather with
            {
                RefreshInterval = WeatherRefreshInterval
            },
            Focus = current.Focus with
            {
                PomodoroWorkMinutes = PomodoroWorkMinutes,
                PomodoroShortBreakMinutes = PomodoroShortBreakMinutes,
                PomodoroLongBreakMinutes = PomodoroLongBreakMinutes,
                KeepAwakeDuringFocus = KeepAwakeDuringFocus
            },
            Voice = current.Voice with
            {
                Harness = Enum.TryParse<VoiceHarnessType>(VoiceHarness, out var vh) ? vh : VoiceHarnessType.Claude,
                ClaudePermission = Enum.TryParse<VoiceClaudePermission>(VoiceClaudePermission, out var vp) ? vp : Koy.Core.Voice.VoiceClaudePermission.Default,
                Model = string.IsNullOrWhiteSpace(VoiceModel) ? "default" : VoiceModel,
                CustomCommand = VoiceCustomCommand,
                WorkingDirectory = VoiceWorkingDirectory,
                TimeoutSeconds = VoiceTimeoutSeconds
            },
            Clipboard = current.Clipboard with
            {
                HistoryEnabled = ClipboardHistoryEnabled
            },
            Search = current.Search with
            {
                RetainPrior = SearchRetainPrior,
                HistoryMode = SearchHistoryMode,
                DisabledSources = new ValueList<string>(SearchSources.Where(s => !s.IsEnabled).Select(s => s.Id))
            }
        };

        _store.Save(updated);
        _lastKnown = updated;
        SettingsSaved?.Invoke();
    }

    /// <summary>user-theme.json klasörünü Gezgin'de açar (klasör yoksa oluşturulur; dosyayı kullanıcı yazar).</summary>
    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    private void OpenUserStyleFolder()
    {
        try
        {
            System.IO.Directory.CreateDirectory(UserStyleFile.DefaultFolder);
            Process.Start(new ProcessStartInfo { FileName = UserStyleFile.DefaultFolder, UseShellExecute = true })?.Dispose();
        }
        catch
        {
        }
    }

    [RelayCommand]
    private void ReloadUserStyle()
    {
        if (Application.Current is { } app)
            ThemeManager.ReloadUserStyle(app);
        RefreshUserStyle();
    }

    private void RefreshUserStyle()
    {
        var result = ThemeManager.UserStyleResult;
        UserStyleDiagnostics.Clear();
        foreach (var line in UserStyleResources.DescribeAll(result))
            UserStyleDiagnostics.Add(line);
        UserStyleStatusText = UserStyleResources.StatusText(
            UserStyleOverridesEnabled, UserStyleFile.GetStamp(UserStyleFile.DefaultPath).Exists, result);
    }

    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    public void RestoreTaskbar()
    {
        TaskbarService.Restore(force: true);
        // Dock çalışıyorsa Koy'un tepsi penceresi de bırakılır (görev çubuğu görünürken Shell_TrayWnd sahipliği alınmaz).
        (Application.Current as App)?.NotifyTaskbarRestoredManually();
    }

    // --- AYAR ARAMASI, YALNIZ DEĞİŞENLER, SAYFA SIFIRLAMA (issue #69) ---
    // Dizin ve satır işaretleme pencerededir (sayfaların kendisinden kurulur); burada yalnız durum ve komutlar var.

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSettingsSearching))]
    private string _settingsSearchQuery = "";

    public bool IsSettingsSearching => !string.IsNullOrWhiteSpace(SettingsSearchQuery);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SettingsSearchNoResult))]
    private IReadOnlyList<SettingsSearchResult> _settingsSearchResults = [];

    public bool SettingsSearchNoResult => IsSettingsSearching && SettingsSearchResults.Count == 0;

    partial void OnSettingsSearchQueryChanged(string value) => OnPropertyChanged(nameof(SettingsSearchNoResult));

    [ObservableProperty]
    private bool _showChangedOnly;

    /// <summary>Varsayılandan farklı ayar anahtarları ("Dock.ShowTray"); pencere satırları buna göre işaretler.</summary>
    public IReadOnlyList<string> ChangedSettingKeys() => SettingsChanges.ChangedKeys(_store.Load(), new AppSettings());

    /// <summary>Sayfa dizinine göre sıfırlanacak hedefler; eşleme Core'da (<see cref="SettingsPageReset.TargetsFor"/>).</summary>
    public static IReadOnlyList<string> ResetSectionsFor(int pageIndex) => SettingsPageReset.TargetsFor(pageIndex);

    /// <summary>
    /// Seçili sayfanın sıfırladıkları. 0.3 penceresinde sayfa birden çok eski bölümü birleştirir ve kenar menüsü yalnız
    /// birincil dizine gider: hedefler o sayfadaki bütün bölümlerden toplanır (Core: <see cref="SettingsPageReset.TargetsForGraphitePage"/>).
    /// </summary>
    private IReadOnlyList<string> SelectedPageResetTargets => KoyWindowGraphiteDesign
        ? SettingsPageReset.TargetsForGraphitePage(SelectedPageIndex)
        : ResetSectionsFor(SelectedPageIndex);

    public bool CanResetPage => SelectedPageResetTargets.Count > 0;

    partial void OnKoyWindowGraphiteDesignChanged(bool value) => OnPropertyChanged(nameof(CanResetPage));

    [ObservableProperty]
    private bool _isPageResetConfirming;

    /// <summary>Son sıfırlamadan sonra kısa bilgi satırı; sayfa değişince kapanır.</summary>
    [ObservableProperty]
    private bool _pageResetDone;

    // Kutuya elle yazılan kalınlık aralık dışındaysa en yakın sınıra çekilir; kutu düzeltilmiş değeri gösterir.
    partial void OnNotchEdgeLineThicknessChanged(int value)
    {
        var clamped = Koy.Core.Notch.NotchEdgeLine.ClampThickness(value);
        if (clamped != value)
            NotchEdgeLineThickness = clamped;
    }

    partial void OnSelectedPageIndexChanged(int value)
    {
        IsPageResetConfirming = false;
        PageResetDone = false;
        OnPropertyChanged(nameof(CanResetPage));
    }

    [RelayCommand]
    private void RequestPageReset()
    {
        PageResetDone = false;
        IsPageResetConfirming = true;
    }

    [RelayCommand]
    private void CancelPageReset() => IsPageResetConfirming = false;

    [RelayCommand]
    private void ConfirmPageReset()
    {
        IsPageResetConfirming = false;
        var sections = SelectedPageResetTargets;
        if (sections.Count == 0)
            return;

        _store.Save(SettingsPageReset.Reset(_store.Load(), sections));
        LoadFromSettings();
        SettingsSaved?.Invoke();
        if (Application.Current is { } current)
            ThemeManager.Apply(current, _store.Load());
        if (Application.Current is App app)
            app.ReloadAllFeatures();
        PageResetDone = true;
    }

    /// <summary>Sıfırlama iki adımlı: ilk tıklama onay ister (yanlışlıkla silmeyi önler).</summary>
    [ObservableProperty]
    private bool _isResetConfirming;

    [RelayCommand]
    public void RequestReset() => IsResetConfirming = true;

    [RelayCommand]
    public void CancelReset() => IsResetConfirming = false;

    [RelayCommand]
    public void ResetSettings()
    {
        IsResetConfirming = false;
        // Kurulum sihirbazı tamamlandı bilgisi korunur; yoksa sıfırlama sihirbazı yeniden açardı.
        _store.Save(FirstRunPolicy.CreateReset(_store.Load()));
        LoadFromSettings();
        SettingsSaved?.Invoke();
        if (Application.Current is { } current)
            ThemeManager.Apply(current, _store.Load());

        // Çalışan çentik ve dock yeni varsayılanlarla yeniden kurulur.
        if (Application.Current is App app)
            app.ReloadAllFeatures();
    }

    // --- KALDIRMA ---
    /// <summary>Uygulama içinden kaldırma mümkün mü; kurulu olmayan sürümde düğme kapalı kalır.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUninstall), nameof(UninstallRowDescription))]
    private UninstallAvailability _uninstallAvailability = AppUninstaller.GetAvailability();

    public bool CanUninstall => UninstallAvailability == UninstallAvailability.Available;

    public string UninstallRowDescription =>
        Strings.Get(CanUninstall ? "UninstallRowDesc" : "UninstallOnlyInstalled");

    /// <summary>Onay görünümü açık mı.</summary>
    [ObservableProperty]
    private bool _isUninstallConfirming;

    /// <summary>"Ayarlarımı sakla": varsayılan işaretli; kaldırma geri alınamayan tek yönlü iş, güvenli taraf saklamak.</summary>
    [ObservableProperty]
    private bool _keepSettingsOnUninstall = true;

    [ObservableProperty]
    private string _uninstallError = "";

    [RelayCommand(CanExecute = nameof(CanUninstall))]
    public void RequestUninstall()
    {
        UninstallError = "";
        KeepSettingsOnUninstall = true;
        IsUninstallConfirming = true;
    }

    [RelayCommand]
    public void CancelUninstall() => IsUninstallConfirming = false;

    [RelayCommand]
    public void ConfirmUninstall()
    {
        if (!CanUninstall)
            return;

        if (AppUninstaller.Begin(KeepSettingsOnUninstall))
            return; // Koy kapanıyor

        UninstallError = Strings.Get("UninstallFailed");
    }

    partial void OnUninstallAvailabilityChanged(UninstallAvailability value) => RequestUninstallCommand.NotifyCanExecuteChanged();

    [RelayCommand]
    public void CopyDiagnostics()
    {
        RefreshMemory();
        var os = Environment.OSVersion.VersionString;
        var dotNet = Environment.Version.ToString();
        var proc = Process.GetCurrentProcess();

        var text = $"Koy v{AppVersion}\nOS: {os}\n.NET: {dotNet}\nPrivate Memory: {MemoryUsageMb:N1} MB\nProcess ID: {proc.Id}";
        try
        {
            Clipboard.SetText(text);
        }
        catch
        {
        }
    }

    [RelayCommand(CanExecute = nameof(CanCheckUpdates))]
    public async Task CheckUpdatesAsync()
    {
        IsCheckingUpdates = true;
        try
        {
            await UpdateClient.CheckAsync(UpdateChannel, "Güncelleme denetimi (elle)");
        }
        finally
        {
            IsCheckingUpdates = false;
            OnPropertyChanged(nameof(LastCheckText));
            OnPropertyChanged(nameof(AboutStatusText));
        }
    }

    [RelayCommand]
    public void OpenUpdateOverlay()
    {
        // Yeni sürüm bilinmiyorsa pencere açılmaz: kurulu sürümü "yayınlandı" diye göstermek yanlış olurdu.
        if (UpdateStatus.AvailableVersion is not { } version)
            return;

        UpdateModalTitleText = Strings.Get("UpdateModalTitle");
        UpdateModalIntroText = string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Get("UpdateModalIntro"), version);

        // Yeni sürümün notları güncelleme beslemesinden gelir (yayın akışı CHANGELOG bölümünü paket notu yapar).
        // Gömülü CHANGELOG yalnız kurulu sürümü bilir; yeni sürüm orada yoksa eski notları göstermek yerine liste boş kalır.
        var (feedNotes, feedLanguage) = ChangelogParser.SelectFeedNotes(UpdateStatus.AvailableUpdate?.TargetFullRelease?.NotesMarkdown, Language);
        var release = ChangelogParser.ExtractVersion(feedNotes, version, feedLanguage)
                      ?? ChangelogParser.ResolveEmbedded(version, Language);

        UpdateHighlights.Clear();
        if (release is not null && release.Highlights.Count > 0)
        {
            foreach (var h in release.Highlights)
                UpdateHighlights.Add(h);
        }

        // İndirme sürerken (pencere kapatılıp menüden yeniden açıldıysa) durumu sıfırlama: ikinci indirme başlamasın.
        if (!IsDownloadingUpdate)
        {
            DownloadProgress = 0;
            UpdateErrorText = "";
        }
        IsUpdateOverlayOpen = true;
    }

    [RelayCommand]
    public void CloseUpdateOverlay()
    {
        if (IsDownloadingUpdate)
            return;
        IsUpdateOverlayOpen = false;
    }

    [RelayCommand]
    public async Task StartUpdateAsync()
    {
        if (UpdateStatus.AvailableUpdate is not { } update)
            return;

        IsDownloadingUpdate = true;
        DownloadProgress = 0;
        UpdateErrorText = "";

        try
        {
            var mgr = UpdateClient.CreateManager(UpdateChannel);
            var dispatcher = System.Windows.Application.Current.Dispatcher;
            await mgr.DownloadUpdatesAsync(update, progress =>
            {
                // Velopack ilerlemeyi arka plan iş parçacığından bildirebilir.
                dispatcher.BeginInvoke(() => DownloadProgress = progress);
            });

            App.SafeRestoreTaskbar();
            mgr.ApplyUpdatesAndRestart(update);
        }
        catch (Exception ex)
        {
            Koy.Core.Diagnostics.CrashLog.Write("Güncelleme indirme", ex);
            IsDownloadingUpdate = false;
            // Sessizce kaybolmasın: pencere açık kalır, kullanıcı yeniden deneyebilir.
            UpdateErrorText = Strings.Get("UpdateDownloadFailed");
        }
    }

    /// <summary>Güncelleme penceresindeki "Bütün notlar": yeni sürümün GitHub sayfası.</summary>
    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    private void OpenReleaseNotes()
    {
        if (UpdateStatus.AvailableVersion is not { } version)
            return;

        try
        {
            Process.Start(new ProcessStartInfo { FileName = UpdateClient.ReleasePageUrl(version), UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Koy.Core.Diagnostics.CrashLog.Write("Sürüm notları bağlantısı", ex);
        }
    }

    [RelayCommand]
    public void OpenWhatsNewOverlay()
    {
        WhatsNewTitleText = string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Get("WhatsNewTitle"), AppVersion);
        var release = ChangelogParser.ResolveEmbedded(AppVersion, Language)
                      ?? ChangelogParser.ParseLatest(ChangelogParser.ReadEmbeddedChangelog(Language), Language);

        WhatsNewHighlights.Clear();
        WhatsNewSections.Clear();
        if (release is not null)
        {
            foreach (var h in release.Highlights)
                WhatsNewHighlights.Add(h);
            foreach (var s in release.Sections)
                WhatsNewSections.Add(s);
        }

        IsWhatsNewOverlayOpen = true;
    }

    [RelayCommand]
    public void CloseWhatsNewOverlay()
    {
        IsWhatsNewOverlayOpen = false;
        var current = _store.Load();
        if (current.General.LastSeenVersion != AppVersion)
        {
            _store.Save(current with { General = current.General with { LastSeenVersion = AppVersion } });
        }
    }

    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    public void OpenGitHub()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://github.com/koyhq/koy",
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    public void OpenWebsite() => OpenExternal("https://koyhq.github.io/koy");

    /// <summary>Esin kaynağı: Nectar (kod ya da görsel alınmadı, yalnız teşekkür).</summary>
    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    public void OpenNectar() => OpenExternal("https://github.com/kua8/Nectar");

    /// <summary>Esin kaynağı: Seelen UI.</summary>
    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    public void OpenSeelenUi() => OpenExternal("https://github.com/eythaann/Seelen-UI");

    private static void OpenExternal(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch
        {
        }
    }

    /// <summary>Hava durumu verisinin kaynağı (Open-Meteo, CC BY 4.0 atfı).</summary>
    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    public void OpenOpenMeteo()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://open-meteo.com/",
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    /// <summary>Cihaz konumunun yer adı kaynağı (OpenStreetMap Nominatim, ODbL atfı).</summary>
    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    public void OpenOpenStreetMap()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://www.openstreetmap.org/copyright",
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    public void ExitApp()
    {
        TaskbarService.Restore();
        Application.Current?.Shutdown();
    }
}
