using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Koy.App.Features.Dock.Tray;
using Koy.App.Features.Settings;
using Koy.App.Features.Status;
using Koy.App.Resources;
using Koy.Core.Animation;
using Koy.Core.Appearance;
using Koy.Core.Display;
using Koy.Core.Dock;
using Koy.Core.Dock.Items;
using Koy.Core.Dock.SystemArea;
using Koy.Core.JumpList;
using Koy.Core.Media;
using Koy.Core.Power;
using Koy.Core.Settings;
using Koy.Core.Shell;
using Koy.Core.StartMenu;
using Koy.Core.Tray;
using Koy.Core.Visibility;
using Koy.Platform.Shell;

namespace Koy.App.Features.Dock;

/// <summary>
/// Dock penceresi için ana ViewModel.
/// Yüzen kapsül ve tam genişlik modlarını, yakınlık davranışlarını (DockDown, ReserveSpace, Dodge, AlwaysHidden)
/// ve 400 ms DWM pencere küçük resim önizlemesini yönetir.
/// </summary>
public sealed partial class DockViewModel : ObservableObject, IDisposable
{
    // Tek canlı ayar nesnesi: DockFeature.ApplySettings her uygulamada bütün ViewModel'lere aynı örneği verir (AdoptSettings).
    private AppSettings _settings;

    // Ek öğeler (ayırıcı, boşluk, saat, çöp kutusu, özel düğme). Hiç ek öğe yoksa bu alanlar boş kalır, dock değişmez.
    private IReadOnlyList<DockItemSpec> _layout = [];
    private IReadOnlyList<string> _effectiveOrder = [];
    private bool _hasExtras;

    // Pil öğesi için güç servisi: yalnız şeritte pil öğesi varken alınır (tembel, sayaçlı paylaşım), bırakılınca serbest.
    private readonly Func<IPowerService>? _acquirePower;
    private readonly Action? _releasePower;
    private IPowerService? _power;
    private bool _batteryInStrip;
    private DispatcherTimer? _clockTimer;
    private readonly DockController _controller;
    private readonly IShellActionService _shellActionService;
    private readonly VisibilityController? _visibilityController;
    private readonly IMediaService? _mediaService;
    private ITrayService? _trayService;
    // Tepsi iş parçacığı okur, arayüz iş parçacığı yazar: kapalıyken simge olayları arayüzü uyandırmasın.
    private volatile bool _trayPopupOpen;
    private int _traySyncQueued;
    private DispatcherTimer? _trayCloseTimer;

    private readonly Spring _translateXSpring;
    private readonly Spring _translateYSpring;
    private readonly Spring _opacitySpring;
    private bool _isAnimating;
    private bool _disposed;

    // Pil tasarrufu politikası hareketi azaltmak istiyor mu (DockFeature güç servisinden besler).
    private bool _batteryReduceMotion;

    /// <summary>
    /// true iken dock kayma, solma ve büyüme yayları anında değer alır. Tek kaynak Motion: Animasyon hızı "Kapalı",
    /// Windows "animasyonları azalt" (Hareketi azalt ayarına uy açıksa) ve pil tasarrufu; bir de bu dock'un güç servisi.
    /// </summary>
    public bool ReduceMotion
    {
        get => _batteryReduceMotion || !Motion.Enabled;
        set => _batteryReduceMotion = value;
    }

    // Animasyon hızı ayarı (Sakin 1,5 / Hızlı 0,65): yay zamanı bununla bölünür. 0 ise ReduceMotion zaten anında atlar.
    private static double TimeScale => Motion.Scale > 0 ? 1.0 / Motion.Scale : 1.0;

    // Büyütme yayı: genel hareket ve "Dock büyütme" anahtarı birlikte (MotionPolicy.ScaleFor).
    private bool MagnifyAnimates => !ReduceMotion && Motion.EnabledFor(MotionPolicy.MotionKind.DockMagnify);

    private DisplayMonitor? _currentMonitor;
    private WindowRect _foregroundWindowBounds = WindowRect.Empty;
    private bool _isForegroundWindowMaximized;
    private bool _isForegroundWindowFullscreen;
    private bool _isMouseAtBottomEdge;
    private bool _isMouseOverDock;
    private bool _isMouseOverPopup;
    // Başlat / Arama / bildirim merkezi bu ekranda açık: dock, Windows görev çubuğu gibi görünür kalır.
    private bool _isShellFlyoutOpen;
    private double _lastContentWidth = 520.0;

    private readonly DispatcherTimer _thumbnailHoverTimer;
    private readonly DispatcherTimer _previewCloseTimer;
    private readonly DispatcherTimer _dodgeHoverTimer;
    private DockItemViewModel? _pendingPreviewItem;

    [ObservableProperty]
    private double _translationX;

    [ObservableProperty]
    private double _translationY;

    public DockEdge Edge => _settings.Dock.Edge;
    public bool IsVertical => Edge is DockEdge.Left or DockEdge.Right;
    public Orientation StripOrientation => IsVertical ? Orientation.Vertical : Orientation.Horizontal;
    public int LengthPercent => _settings.Dock.LengthPercent;
    public double EdgeOffsetDip => _settings.Dock.EdgeOffsetDip;
    public Thickness InnerPadding => new(DockLayoutLimits.ClampInnerPaddingDip(_settings.Dock.InnerPaddingDip));
    public Thickness SlotMargin
    {
        get
        {
            var spacing = DockLayoutLimits.ClampIconSpacingDip(_settings.Dock.IconSpacingDip);
            return IsVertical
                ? new Thickness(0, spacing / 2.0, 0, spacing / 2.0)
                : new Thickness(spacing / 2.0, 0, spacing / 2.0, 0);
        }
    }
    public PlacementMode PreviewPlacement => Edge switch
    {
        DockEdge.Top => PlacementMode.Bottom,
        DockEdge.Left => PlacementMode.Right,
        DockEdge.Right => PlacementMode.Left,
        _ => PlacementMode.Top
    };
    public double PreviewVerticalOffset => Edge switch
    {
        DockEdge.Top => 10,
        DockEdge.Bottom => -10,
        _ => 0
    };
    public double PreviewHorizontalOffset => Edge switch
    {
        DockEdge.Left => 10,
        DockEdge.Right => -10,
        _ => 0
    };

    public double SeparatorWidth => IsVertical ? 24.0 : 1.0;
    public double SeparatorHeight => IsVertical ? 1.0 : 24.0;
    public Thickness SeparatorMargin => IsVertical ? new Thickness(0, 4, 0, 4) : new Thickness(4, 0, 4, 0);

    public double DodgeHandleWidth => IsVertical ? DockPositionResolver.DodgeHandleHeightDip : DockPositionResolver.DodgeHandleWidthDip;
    public double DodgeHandleHeight => IsVertical ? DockPositionResolver.DodgeHandleWidthDip : DockPositionResolver.DodgeHandleHeightDip;
    public HorizontalAlignment DodgeHandleHorizontalAlignment => Edge switch
    {
        DockEdge.Left => HorizontalAlignment.Left,
        DockEdge.Right => HorizontalAlignment.Right,
        _ => HorizontalAlignment.Center
    };
    public VerticalAlignment DodgeHandleVerticalAlignment => Edge switch
    {
        DockEdge.Top => VerticalAlignment.Top,
        DockEdge.Bottom => VerticalAlignment.Bottom,
        _ => VerticalAlignment.Center
    };
    public Thickness DodgeHandleMargin => Edge switch
    {
        DockEdge.Top => new Thickness(0, 4, 0, 0),
        DockEdge.Left => new Thickness(4, 0, 0, 0),
        DockEdge.Right => new Thickness(0, 0, 4, 0),
        _ => new Thickness(0, 0, 0, 4)
    };

    public Thickness FullWidthBorderThickness => Edge switch
    {
        DockEdge.Top => new Thickness(0, 0, 0, 1),
        DockEdge.Left => new Thickness(0, 0, 1, 0),
        DockEdge.Right => new Thickness(1, 0, 0, 0),
        _ => new Thickness(0, 1, 0, 0)
    };
    public Thickness FullWidthPadding => IsVertical ? new Thickness(0, 12, 0, 12) : new Thickness(12, 0, 12, 0);

    /// <summary>0.3 Grafit Ada görünümü (dikey tam genişlik hariç, bkz. DockGraphite.Applies). Mantık alt modelde.</summary>
    public DockGraphiteViewModel Graphite { get; }

    /// <summary>Yay hareketi sürüyor (kare döngüsü bağlı). UiSnapshots ölçüm sahnesi bekler.</summary>
    public bool IsAnimating => _isAnimating;

    /// <summary>Alt modellerin (Grafit hareketi) kare döngüsünü başlatması.</summary>
    internal void RequestAnimation()
    {
        _isAnimating = true;
        AnimationNeeded?.Invoke(this, EventArgs.Empty);
    }

    [ObservableProperty]
    private double _opacity = 1.0;

    [ObservableProperty]
    private bool _isVisible = true;

    [ObservableProperty]
    private bool _magnificationEnabled;

    // Düzen ve yakınlık modu durumu
    [ObservableProperty]
    private bool _isFullWidthMode;

    [ObservableProperty]
    private bool _isSnapped;

    [ObservableProperty]
    private bool _isHandleVisible;

    /// <summary>Gizli dock'un altındaki ince çizgi (ayar açık, dock gizli, tam ekran yok). Anında değişir, animasyonsuzdur.</summary>
    [ObservableProperty]
    private bool _isEdgeLineVisible;

    [ObservableProperty]
    private double _dockHeight = 60.0;

    [ObservableProperty]
    private double _capsuleWidth = double.NaN;

    [ObservableProperty]
    private double _capsuleHeight = 60.0;

    [ObservableProperty]
    private Thickness _dockMargin = new(12, 12, 12, 10);

    [ObservableProperty]
    private CornerRadius _capsuleCornerRadius = new(18);

    [ObservableProperty]
    private bool _showStartButton = true;

    [ObservableProperty]
    private bool _showFolders = true;

    [ObservableProperty]
    private bool _showBadges = true;

    private readonly DockPresentationStyle _presentation;

    // Sistem tepsisi: simgeler yalnız pencere açıkken eşitlenir ve çözülür (boştayken iş yok).
    [ObservableProperty]
    private bool _isTrayPopupOpen;

    [ObservableProperty]
    private bool _hasTrayIcons;

    /// <summary>Tepsi düğmesi yalnız tepsi penceresi gerçekten çalışıyorsa görünür (başlatma başarısızsa gizli).</summary>
    public bool HasTray => _trayService is { IsRunning: true };

    // Sağ bölümün neyi göstereceği Core'daki kuraldan gelir (kapsül ve tam genişlik aynısını kullanır).
    private DockRightSection RightSection =>
        DockRightSection.Resolve(ShowFolders, ShowRecents, HasTray, _settings.Dock.SmallTray);

    /// <summary>Uygulamalarla Koy menüsü arasındaki ilk ayırıcı: yalnız ortada gösterilecek bir düğme varsa görünür.</summary>
    public bool ShowRightSection => RightSection.ShowFirstSeparator;

    /// <summary>Tam boy tepsi düğmesi (Küçük tepsi kapalıyken, ayırıcıların arasında).</summary>
    public bool ShowFullTray => RightSection.ShowFullTray;

    /// <summary>Dar ok biçimindeki tepsi düğmesi (Küçük tepsi açıkken, Koy menüsü düğmesinin sağında).</summary>
    public bool ShowSmallTray => RightSection.ShowSmallTray;

    /// <summary>Küçük tepsi okunun genişliği (DIP).</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "XAML binding")]
    public double SmallTrayWidth => DockRightSection.SmallTrayWidthDip;

    // Son kullanılanlar: yığın düğmesi; liste yalnız düğmeye tıklanınca okunur (sürekli izleme yok), kapanınca bırakılır.
    private readonly IRecentFilesService? _recentFiles;

    /// <summary>Uygulama simgesinin sağ tık menüsündeki atlama listesi; yalnız menü açılınca okunur.</summary>
    public IJumpListService? JumpLists { get; }

    /// <summary>Başlat düğmesinin sağ tık menüsü (Win+X karşılığı); yoksa sağ tık bir şey açmaz.</summary>
    public StartMenuActions? StartContextMenu { get; }

    /// <summary>Son kullanılanlar düğmesi görünür mü (ayar açık ve servis var).</summary>
    public bool ShowRecents => _settings.Dock.ShowRecents && _recentFiles is not null;

    [ObservableProperty]
    private bool _isRecentsOpen;

    public ObservableCollection<RecentFile> RecentFiles { get; } = [];

    public bool HasRecentFiles => RecentFiles.Count > 0;

    [RelayCommand]
    private async Task ToggleRecentsAsync()
    {
        if (_recentFiles is null)
            return;

        if (IsRecentsOpen)
        {
            IsRecentsOpen = false;
            return;
        }

        ClosePreviewNow();

        IReadOnlyList<RecentFile> items;
        try
        {
            items = await Task.Run(() => _recentFiles.GetRecent());
        }
        catch
        {
            items = [];
        }

        RecentFiles.Clear();
        foreach (var item in items)
            RecentFiles.Add(item);

        OnPropertyChanged(nameof(HasRecentFiles));
        IsRecentsOpen = true;
    }

    /// <summary>Listeden bir dosya seçildi: Windows ilişkili uygulamayla açar, liste kapanır.</summary>
    public void OpenRecent(RecentFile file)
    {
        IsRecentsOpen = false;
        _shellActionService.Launch(file.OpenPath);
    }

    partial void OnIsRecentsOpenChanged(bool value)
    {
        if (!value)
        {
            RecentFiles.Clear();
            OnPropertyChanged(nameof(HasRecentFiles));
        }

        EvaluatePosition(_lastContentWidth);
    }

    /// <summary>Taşma penceresindeki simgeler (tam genişlikte yalnız "Taşma" olanlar; kapsülde gizli olmayanların hepsi).</summary>
    public ObservableCollection<TrayIconViewModel> TrayIcons { get; } = [];

    /// <summary>
    /// Tam genişlik sistem alanında doğrudan görünen tepsi simgeleri (uygulama başına ayar "Göster"). Windows görev çubuğundaki
    /// gibi taşma okunun yanında durur; kapsülde ve sistem alanı yokken boştur.
    /// </summary>
    public ObservableCollection<TrayIconViewModel> VisibleTrayIcons { get; } = [];

    /// <summary>Windows 11 görev çubuğu düzeni (sol, orta ve sağ uç); yalnız tam genişlik ve yatay kenarda (Core: TaskbarLayout).</summary>
    public TaskbarLayoutDecision Taskbar => TaskbarLayout.Resolve(
        Status is not null && _settings.Dock.Style == DockStyleMode.FullWidth, IsVertical, _settings.Dock.IconAlignment, HasTray, Status?.HasBattery == true,
        TaskbarOptions.From(_settings.Dock));

    /// <summary>Sistem alanı (sağ uç) parçaları.</summary>
    public DockSystemAreaLayout SystemArea => Taskbar.SystemArea;

    /// <summary>Windows düzeni çiziliyor: Başlat, Ara, Görev görünümü ve pencere öğeleri; eski sol bölüm (Başlat + çalan müzik) yerine.</summary>
    public bool ShowTaskbar => Taskbar.IsActive;

    /// <summary>Eski sol bölüm (kapsül, dikey kenar ve Windows düzeni yokken).</summary>
    public bool ShowLegacyLeftSection => !Taskbar.IsActive;

    /// <summary>Orta bölümdeki grubun (Başlat, Ara, Görev görünümü, uygulamalar) hizası: Windows düzeninde Orta/Sol, eskisinde ayardaki.</summary>
    public HorizontalAlignment CenterGroupAlignment => Taskbar.IsActive
        ? (Taskbar.Alignment == TaskbarAlignment.Left ? HorizontalAlignment.Left : HorizontalAlignment.Center)
        : StripAlignment;

    /// <summary>Çalan müzik hapı Windows düzeninde yoktur.</summary>
    public bool ShowNowPlayingPill => HasNowPlaying && !Taskbar.IsActive;

    /// <summary>Sistem alanı çiziliyor: sağ bölümde eski düğmeler (İndirilenler, Son kullanılanlar, Koy menüsü) yerine o gelir.</summary>
    public bool ShowSystemArea => SystemArea.IsActive;

    /// <summary>Eski sağ bölüm (kapsül ve dikey kenar).</summary>
    public bool ShowLegacyRightSection => !ShowSystemArea;

    /// <summary>Sistem alanının ince "Masaüstünü göster" şeridinin genişliği (DIP).</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "XAML binding")]
    public double DesktopStripWidth => DockSystemArea.DesktopStripWidthDip;

    // Tam Genişlik Modu: Çalan müzik hapı (Sol bölüm)
    [ObservableProperty]
    private string _nowPlayingTitle = Strings.NoMediaPlaying;

    [ObservableProperty]
    private string _nowPlayingArtist = "Koy";

    [ObservableProperty]
    private ImageSource? _nowPlayingCover;

    [ObservableProperty]
    private bool _hasNowPlaying;

    [ObservableProperty]
    private double _iconSize = 28.0;

    [ObservableProperty]
    private double _itemSize = 38.0;

    /// <summary>
    /// Tam genişlik çubuğun yüzeyi: etkin malzemenin opaklığında (Katı opak, Buzlu %86, Cam %72; okunabilirlik
    /// koruması dahil). Dock penceresi katmanlı (AllowsTransparency) olduğundan DWM akrilik uygulanamaz; bulanıklık yok.
    /// </summary>
    [ObservableProperty]
    private Brush _fullWidthSurface = Brushes.Black;

    /// <summary>Yüzen kapsülün yüzeyi: Katı'da bugünkü %90 (#E618181B), saydam seviyede o seviyenin opaklığı.</summary>
    [ObservableProperty]
    private Brush _capsuleSurface = Brushes.Black;

    /// <summary>Simge karosu zeminleri (etkin, üstüne gelinen) ve kenarlığı; Katı'da eski fırçalar, kenarlık yok. DockItemsStrip bağlar.</summary>
    [ObservableProperty]
    private Brush _tileActiveFill = Brushes.Transparent;

    [ObservableProperty]
    private Brush _tileHoverFill = Brushes.Transparent;

    [ObservableProperty]
    private Brush _tileBorderBrush = Brushes.Transparent;

    [ObservableProperty]
    private Thickness _tileBorderThickness;

    /// <summary>Tam genişlik kenarlığı: Katı'da KoyDockBorder, Buzlu/Cam'da parlak iç kenar çizgisi.</summary>
    [ObservableProperty]
    private Brush _fullWidthBorderBrush = Brushes.Transparent;

    /// <summary>Kapsül kenarlığı: Katı'da KoyDockCapsuleBorder, Buzlu/Cam'da iç kenardan dışa inen ışıklı çizgi.</summary>
    [ObservableProperty]
    private Brush _capsuleBorderBrush = Brushes.Transparent;

    private readonly AppSettings _materialSettings;

    // Taban renkler KoyDockSurface / KoyDockCapsuleSurface kaynaklarından okunur (varsayılan #121216 / #18181B); tema
    // paketi ya da kullanıcı stil dosyası onları değiştirince ThemeManager.Applied ile yenilenir. Malzeme opaklığı
    // taban rengin RGB'sine uygulanır (kaynağın kendi alfası yok sayılır).
    private static readonly Color DefaultFullWidthColor = Color.FromRgb(0x12, 0x12, 0x16);
    private static readonly Color DefaultCapsuleColor = Color.FromRgb(0x18, 0x18, 0x1B);

    private static Color ReadColor(string key, Color fallback) =>
        System.Windows.Application.Current?.TryFindResource(key) is SolidColorBrush b ? b.Color : fallback;

    private static readonly Color DefaultTileActive = Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);
    private static readonly Color DefaultTileHover = Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);
    private static readonly Color DefaultHighlightColor = Colors.White;
    private static readonly Color DefaultFullWidthBorder = Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF);
    private static readonly Color DefaultCapsuleBorder = Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);

    private static Brush ReadBrush(string key, Color fallback)
    {
        if (System.Windows.Application.Current?.TryFindResource(key) is Brush b)
            return b;
        var f = new SolidColorBrush(fallback);
        f.Freeze();
        return f;
    }

    // Hangi ipucu hangi malzeme ve kenarda: Core/Dock/DockMaterialPolicy; burada yalnız dondurulmuş fırçaya çevrilir.
    private void UpdateMaterialSurfaces()
    {
        var level = MaterialState.ForDock(_materialSettings);
        // Klasik tam genişlik (Windows görev çubuğu düzeni) sistem temasına uyar: aynı roller KoyTaskbar* fırçalarından okunur.
        // 0.3 Grafit ada/şerit kendi koyu paletini (DockGraphiteResources) korur (Graphite kurucuda daha sonra kurulur).
        var follow = Taskbar.IsActive && !DockGraphite.Applies(_settings.Dock);
        string K(string key) => follow ? TaskbarTheme.TokenFor(key) : key;
        var highlight = ReadColor(K("KoyDockHighlight"), DefaultHighlightColor);

        var fullLook = DockMaterialPolicy.For(level, Edge, fullWidth: true);
        FullWidthSurface = DockSurfaceBrushes.Surface(fullLook, ReadColor(K("KoyDockSurface"), DefaultFullWidthColor));
        FullWidthBorderBrush = DockSurfaceBrushes.Border(fullLook, ReadBrush(K("KoyDockBorder"), DefaultFullWidthBorder), highlight, gradient: false);

        var capsuleLook = DockMaterialPolicy.For(level, Edge, fullWidth: false);
        CapsuleSurface = DockSurfaceBrushes.Surface(capsuleLook, ReadColor("KoyDockCapsuleSurface", DefaultCapsuleColor));
        CapsuleBorderBrush = DockSurfaceBrushes.Border(capsuleLook, ReadBrush("KoyDockCapsuleBorder", DefaultCapsuleBorder), highlight, gradient: true);

        // Simge karoları (etkin / üstüne gelinen): iki dock'ta aynı; Katı'da eski KoyDockActive / KoyDockHover fırçası, kenarlık yok.
        TileActiveFill = DockSurfaceBrushes.TileFill(fullLook, ReadBrush(K("KoyDockActive"), DefaultTileActive), highlight, hover: false);
        TileHoverFill = DockSurfaceBrushes.TileFill(fullLook, ReadBrush(K("KoyDockHover"), DefaultTileHover), highlight, hover: true);
        TileBorderBrush = DockSurfaceBrushes.TileBorder(fullLook, highlight);
        TileBorderThickness = fullLook.HasTile ? new Thickness(1) : new Thickness(0);
    }

    private void OnMaterialChanged() => UpdateMaterialSurfaces();

    /// <summary>Simgeler en küçük boyutta bile sığmıyor: şerit sınırında kırpılır (aksi halde yan bölümlere taşardı).</summary>
    [ObservableProperty]
    private bool _isStripClipped;

    /// <summary>Uygulama şeridinin en çok genişliği: simgeler en küçük boyutta bile sığmazsa şerit bu sınırda kırpılır.</summary>
    [ObservableProperty]
    private double _itemsMaxWidth = double.PositiveInfinity;

    // Ayardaki simge boyutu; ekrana sığmayınca IconSize bundan küçülür, yer açılınca geri büyür.
    private double _preferredIconSize = 28.0;

    // Tam genişlikte orta sütunun gerçek genişliği (görünüm bildirir); kapsülde kullanılmaz.
    private double _centerWidth;

    // Kapsülün ölçülmüş sabit payları (DIP): sol/sağ pencere kenar boşluğu, iç dolgu + çerçeve, ayırıcı (1 + 4 + 4).
    private const double CapsuleWindowSideMargins = 24.0;
    private const double CapsulePaddingAndBorder = 18.0;
    private const double CapsuleSeparatorWidth = 9.0;

    // DWM Canlı Önizleme Açılır Penceresi
    [ObservableProperty]
    private bool _isPreviewPopupOpen;

    [ObservableProperty]
    private DockItemViewModel? _previewItem;

    [ObservableProperty]
    private UIElement? _previewPlacementTarget;

    public ObservableCollection<DockEntryViewModel> Items { get; } = [];

    /// <summary>Dock gizli ve kenardan açılabilir: kenar zamanlayıcısı çalışmalı.</summary>
    public bool NeedsEdgeWatch { get; private set; }

    public event EventHandler? EdgeWatchChanged;
    public event EventHandler? AnimationNeeded;
    public event EventHandler? AnimationStopped;
    public event Action? RequestReposition;

    /// <summary>Stile göre geçerli yakınlık modu: tam genişlikte yalnız Yer ayır (hep göster) ve Hep gizli (otomatik gizle).</summary>
    public DockProximityMode EffectiveProximity =>
        DockProximityMapping.Effective(_settings.Dock.Style, _settings.Dock.Proximity);

    /// <summary>Tam genişlikte ikon şeridinin yeri. Ayar değişince ViewModel yeniden kurulur (DockSettingsDiff), bildirim gerekmez.</summary>
    public HorizontalAlignment StripAlignment => _settings.Dock.IconAlignment switch
    {
        DockIconAlignment.Left => HorizontalAlignment.Left,
        DockIconAlignment.Right => HorizontalAlignment.Right,
        _ => HorizontalAlignment.Center
    };

    /// <summary>Dikey tam genişlikte ikon şeridinin dikey yeri.</summary>
    public VerticalAlignment VerticalStripAlignment => _settings.Dock.IconAlignment switch
    {
        DockIconAlignment.Left => VerticalAlignment.Top,
        DockIconAlignment.Right => VerticalAlignment.Bottom,
        _ => VerticalAlignment.Center
    };

    /// <summary>Başlat düğmesinin simgesi. Ayar değişince ViewModel yeniden kurulur (DockSettingsDiff), bildirim gerekmez.</summary>
    public ImageSource? StartIcon { get; }

    public DockController Controller => _controller;
    public AppSettings Settings => _settings;

    // Simge paketi ve uygulama başına değişim. Ayar değişince ViewModel yeniden kurulur (DockSettingsDiff), örnek de yenilenir.
    private readonly DockAppIcons _appIcons;

    private void AttachAppIcon(DockItemViewModel vm)
    {
        vm.IconOwner = this;
        if (!_appIcons.IsActive)
            return;

        var custom = _appIcons.Resolve(vm.Model);
        var hasOverride = _appIcons.HasOverride(vm.Model);
        if (custom is not null || hasOverride)
            vm.ApplyAppIcon(custom, hasOverride);
    }

    /// <summary>"Simgeyi değiştir...": PNG/ICO seçtirir, doğrulanmış yolu bütün anahtarlarıyla kaydeder, dock yeniden kurulur.</summary>
    public void ChangeAppIcon(DockItemViewModel item)
    {
        var keys = AppIconKey.All(item.Model.AppUserModelId, item.Model.Id);
        if (keys.Count == 0)
            return;

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Strings.Get("DockItemIconPickTitle"),
            Filter = Strings.Get("DockItemIconPickFilter"),
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
            return;

        // Dosya, ayara yazılmadan önce gerçekten çözülebiliyor olmalı; bozuk dosya sessizce yok sayılır.
        if (DockStartIconLoader.LoadFile(dialog.FileName) is null)
            return;

        var overrides = new ValueDictionary<string>(_settings.Appearance.AppIconOverrides);
        var accepted = false;
        foreach (var key in keys)
            accepted |= AppIconOverrides.TrySet(overrides, key, dialog.FileName);

        if (accepted)
            SaveAppIconOverrides(overrides);
    }

    /// <summary>"Simgeyi sıfırla": öğenin bütün anahtarlarındaki değişimi siler.</summary>
    public void ResetAppIcon(DockItemViewModel item)
    {
        var overrides = new ValueDictionary<string>(_settings.Appearance.AppIconOverrides);
        foreach (var key in AppIconKey.All(item.Model.AppUserModelId, item.Model.Id))
            AppIconOverrides.Reset(overrides, key);

        SaveAppIconOverrides(overrides);
    }

    // Bellekteki ayar bilerek değiştirilmez: ReloadDock eski ve yeni ayarı karşılaştırıp (DockSettingsDiff) dock'u kurar.
    private static void SaveAppIconOverrides(ValueDictionary<string> overrides)
    {
        DockFeature.SaveAppIconOverrides(overrides);
        (Application.Current as App)?.ReloadDock();
    }

    /// <summary>
    /// Tam genişlikte (klasik, dikey ya da 0.3 Grafit şerit) sabitlenmiş ayarlar (<see cref="TaskbarLayout.Effective"/>: ayarlar
    /// sayfasında gizlenen satırlar sızmaz); kapsülde kullanıcının ayarı. Yalnız
    /// <c>Dock</c> bölümü kopyalanır, öteki bölümler (sabit sırası, klasörler) aynı nesneyi paylaşır.
    /// </summary>
    private static AppSettings EffectiveSettings(AppSettings settings) =>
        settings.Dock.Style == DockStyleMode.FullWidth
            ? settings with { Dock = TaskbarLayout.Effective(settings.Dock) }
            : settings;

    /// <summary>Ayar nesnesini değiştirir (yerinde ayar uygulaması): sabit sırası/klasör yazımları ile okuyucular aynı nesneyi görür.</summary>
    public void AdoptSettings(AppSettings settings)
    {
        _settings = EffectiveSettings(settings);
        OnPropertyChanged(nameof(Edge));
        OnPropertyChanged(nameof(IsVertical));
        OnPropertyChanged(nameof(StripOrientation));
        OnPropertyChanged(nameof(LengthPercent));
        OnPropertyChanged(nameof(EdgeOffsetDip));
        OnPropertyChanged(nameof(InnerPadding));
        OnPropertyChanged(nameof(SlotMargin));
        OnPropertyChanged(nameof(PreviewPlacement));
        OnPropertyChanged(nameof(PreviewVerticalOffset));
        OnPropertyChanged(nameof(PreviewHorizontalOffset));
        OnPropertyChanged(nameof(SeparatorWidth));
        OnPropertyChanged(nameof(SeparatorHeight));
        OnPropertyChanged(nameof(SeparatorMargin));
        OnPropertyChanged(nameof(DodgeHandleWidth));
        OnPropertyChanged(nameof(DodgeHandleHeight));
        OnPropertyChanged(nameof(DodgeHandleHorizontalAlignment));
        OnPropertyChanged(nameof(DodgeHandleVerticalAlignment));
        OnPropertyChanged(nameof(DodgeHandleMargin));
        OnPropertyChanged(nameof(FullWidthBorderThickness));
        UpdateMaterialSurfaces(); // sheen yönü kenarı izler
        OnPropertyChanged(nameof(FullWidthPadding));
        OnPropertyChanged(nameof(StripAlignment));
        OnPropertyChanged(nameof(VerticalStripAlignment));
        foreach (var item in Items)
            item.IsVertical = IsVertical;
        RecomputeFit();
        EvaluatePosition(_lastContentWidth);
    }

    // Bu dock'un bulunduğu monitörün sınırları (piksel). Yalnız "yalnız bu monitörün pencereleri" ayarında kullanılır.
    private WindowRect? _monitorBounds;

    /// <summary>Dock'un monitörü değişti (ekran düzeni): süzgeç yeni sınırlarla yeniden uygulanır.</summary>
    public void SetMonitorBounds(WindowRect bounds)
    {
        if (_monitorBounds == bounds)
            return;

        _monitorBounds = bounds;
        if (_settings.Dock.WindowMonitorScope == DockWindowMonitorScope.CurrentMonitor)
            UpdateItems();
    }

    private IReadOnlyList<DockItem> VisibleModels() =>
        _settings.Dock.WindowMonitorScope == DockWindowMonitorScope.CurrentMonitor && _monitorBounds is { } bounds
            ? DockMonitorFilter.Apply(_controller.Items, bounds, _controller.ForegroundHandle)
            : _controller.Items;
    public DockStatusViewModel? Status { get; }

    /// <summary>Pencere öğeleri (hava durumu) verisi; yalnız tam genişlik dock'ta vardır.</summary>
    public DockWeatherViewModel? Weather { get; }

    public DockViewModel(
        AppSettings settings,
        DockController controller,
        IShellActionService shellActionService,
        VisibilityController? visibilityController = null,
        DockStatusViewModel? status = null,
        IMediaService? mediaService = null,
        ITrayService? trayService = null,
        IRecentFilesService? recentFiles = null,
        IJumpListService? jumpLists = null,
        StartMenuActions? startMenu = null,
        Func<IPowerService>? acquirePower = null,
        Action? releasePower = null,
        DockWeatherViewModel? weather = null)
    {
        _acquirePower = acquirePower;
        _releasePower = releasePower;
        Weather = weather;
        Status = status;
        // Tam genişlikte Windows'ta olmayan ya da farklı davranan ayarlar sabitlenir (TaskbarLayout.Effective).
        settings = EffectiveSettings(settings);
        _settings = settings;
        _appIcons = new DockAppIcons(settings);
        _recentFiles = recentFiles;
        JumpLists = jumpLists;
        StartContextMenu = startMenu;
        if (Status is not null && Weather is not null)
            Status.MinuteElapsed += Weather.Request;
        _controller = controller;
        _shellActionService = shellActionService;
        _visibilityController = visibilityController;
        _mediaService = mediaService;
        _trayService = trayService;

        _iconSize = settings.Dock.IconSize > 0 ? settings.Dock.IconSize : 28.0;
        _preferredIconSize = _iconSize;
        _itemSize = DockFitMath.ItemSizeFor(_iconSize);

        _magnificationEnabled = settings.Dock.HoverMagnify;

        _isFullWidthMode = settings.Dock.Style == DockStyleMode.FullWidth;
        _showStartButton = settings.Dock.ShowStartButton;
        // Düğme gizliyken dosya okunmaz.
        StartIcon = settings.Dock.ShowStartButton ? DockStartIconLoader.Load(settings) : null;
        _showFolders = settings.Dock.ShowFolders;
        _showBadges = settings.Dock.ShowBadges;
        _presentation = DockPresentationStyle.From(settings.Dock);

        _materialSettings = settings;
        UpdateMaterialSurfaces();
        MaterialState.Changed += OnMaterialChanged;
        ThemeManager.Applied += OnMaterialChanged;

        _translateXSpring = new Spring(0) { Stiffness = 280, Damping = 25 };
        _translateYSpring = new Spring(0) { Stiffness = 280, Damping = 25 };
        _opacitySpring = new Spring(1.0) { Stiffness = 200, Damping = 24 };

        _thumbnailHoverTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(Math.Max(50, settings.Dock.ThumbnailDelayMs))
        };
        _thumbnailHoverTimer.Tick += OnThumbnailTimerTick;

        _previewCloseTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(200)
        };
        _previewCloseTimer.Tick += OnPreviewCloseTimerTick;

        _dodgeHoverTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(Math.Max(50, settings.Dock.DodgeDelayMs))
        };
        _dodgeHoverTimer.Tick += OnDodgeHoverTimerTick;

        _controller.ItemsChanged += OnControllerItemsChanged;
        _controller.FullscreenStateChanged += OnFullscreenStateChanged;

        if (_visibilityController is not null)
        {
            _visibilityController.Changed += OnVisibilityChanged;
        }

        if (_mediaService is not null)
        {
            _mediaService.Changed += OnMediaChanged;
            UpdateMediaInfo(_mediaService.Current);
        }

        DockContextMenuManager.ActiveMenuChanged += OnActiveMenuChanged;

        if (_trayService is not null)
        {
            _trayService.IconsChanged += OnTrayIconsChanged;
        }

        Graphite = new DockGraphiteViewModel(this, settings.Dock, DockGraphiteResources.OsBuild);
        SyncVisibleTrayIcons();
        UpdateItems();
    }

    /// <summary>
    /// Tepsi servisini takar ya da çıkarır (görev çubuğu gizlenince / geri gelince). Arayüz iş parçacığında çağrılır.
    /// Çıkarılınca açık pencere kapanır ve simge görüntüleri bırakılır.
    /// </summary>
    public void SetTrayService(ITrayService? service)
    {
        if (ReferenceEquals(_trayService, service))
            return;

        if (_trayService is not null)
            _trayService.IconsChanged -= OnTrayIconsChanged;

        _trayService = service;

        if (service is not null)
            service.IconsChanged += OnTrayIconsChanged;

        IsTrayPopupOpen = false;
        TrayIcons.Clear();
        HasTrayIcons = false;
        VisibleTrayIcons.Clear();
        OnPropertyChanged(nameof(HasTray));
        OnPropertyChanged(nameof(Taskbar));
        OnPropertyChanged(nameof(SystemArea));
        OnPropertyChanged(nameof(ShowSystemArea));
        OnPropertyChanged(nameof(ShowLegacyRightSection));
        SyncVisibleTrayIcons();
        OnPropertyChanged(nameof(ShowRightSection));
        OnPropertyChanged(nameof(ShowFullTray));
        OnPropertyChanged(nameof(ShowSmallTray));
        RecomputeFit();
    }

    [RelayCommand]
    private void ToggleTray()
    {
        if (_trayService is null)
            return;

        if (IsTrayPopupOpen)
        {
            IsTrayPopupOpen = false;
            return;
        }

        ClosePreviewNow();
        _trayService.RemoveDeadIcons();
        SyncTrayIcons();
        IsTrayPopupOpen = true;
    }

    /// <summary>Tepsi simgesine tıklandı: uygulamaya Windows görev çubuğunun göndereceği mesajları iletir.</summary>
    public void SendTrayMouse(TrayIconViewModel icon, TrayMouseAction action, WindowRect dockRect = default)
    {
        if (_trayService is null)
            return;

        CursorHelper.GetPosition(out var x, out var y);
        // Çıpa dock'un üzerine düşerse uygulamanın menüsü dock'un içine açılırdı: dock'un üst kenarının üstüne çekilir.
        (x, y) = TrayMenuAnchor.ClampAboveDock(x, y, dockRect);
        _trayService.SendMouse(icon.Key, action, x, y);

        if (action == TrayMouseAction.LeftClick)
        {
            // Bazı uygulamalar çift tıklama bekler; pencere çift tıklama süresi kadar açık kalır.
            _trayCloseTimer ??= CreateTrayCloseTimer();
            _trayCloseTimer.Stop();
            _trayCloseTimer.Start();
        }
        else if (action != TrayMouseAction.RightClick)
        {
            // Çift tık uygulamanın penceresini açar; tepsi penceresi önünü kapatmasın.
            // Sağ tıkta pencere AÇIK kalır: menü açıkken görünür, seçim ya da dış tıklamayla kapanır
            // (kapatma kararı TrayPopupDismissPolicy'de, yoklama TrayButton'da).
            IsTrayPopupOpen = false;
        }
    }

    private DispatcherTimer CreateTrayCloseTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(CursorHelper.DoubleClickTimeMs) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            IsTrayPopupOpen = false;
        };
        return timer;
    }

    partial void OnIsTrayPopupOpenChanged(bool value)
    {
        _trayPopupOpen = value;
        if (value)
        {
            _trayClearTimer?.Stop();
        }
        else
        {
            _trayCloseTimer?.Stop();
            // Kapanış animasyonu süresince simgeler görünür kalır; sonra bırakılır (kapalıyken bellekte tutulmaz).
            _trayClearTimer ??= CreateTrayClearTimer();
            _trayClearTimer.Stop();
            _trayClearTimer.Start();
        }

        EvaluatePosition(_lastContentWidth);
    }

    private DispatcherTimer? _trayClearTimer;

    private DispatcherTimer CreateTrayClearTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!IsTrayPopupOpen)
            {
                TrayIcons.Clear();
                _trayExeByOwner.Clear();
            }
        };
        return timer;
    }

    private void OnTrayIconsChanged(object? sender, EventArgs e)
    {
        // Tepsi iş parçacığından gelir. Pencere kapalıyken ve doğrudan görünen simge yokken arayüze hiç dönülmez:
        // açılırken liste zaten baştan okunur. Sistem alanı varken görünen simgeler olay gelince tazelenir (yoklama yok).
        if (!_trayPopupOpen && !SystemArea.ShowVisibleTray)
            return;

        // Sık değişen simgelerde (animasyonlu ipucu, rozet) arka arkaya iş biriktirme: bekleyen tek bir eşitleme yeter.
        if (Interlocked.Exchange(ref _traySyncQueued, 1) == 1)
            return;

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            Volatile.Write(ref _traySyncQueued, 0);
            return;
        }

        dispatcher.InvokeAsync(() =>
        {
            Volatile.Write(ref _traySyncQueued, 0);
            if (IsTrayPopupOpen)
                SyncTrayIcons();
            SyncVisibleTrayIcons();
        }, DispatcherPriority.Background);
    }

    private void SyncTrayIcons()
    {
        if (_trayService is null)
            return;

        // Uygulama başına görünürlük (issue #77): Gizli olanlar tepsi penceresine hiç girmez. Exe adı sahip pencere
        // başına bir kez okunur; pencere kapanınca önbellek simgelerle birlikte bırakılır.
        var perApp = _settings.Dock.TrayAppVisibility ?? new ValueDictionary<TrayIconVisibility>();
        var newDefault = _settings.Dock.NewTrayIconVisibility;
        // Sistem alanı varken "Göster" simgeler doğrudan görünür (VisibleTrayIcons); taşma penceresinde yalnız "Taşma" olanlar kalır.
        var inlineShown = SystemArea.ShowVisibleTray;
        var models = _trayService.GetVisibleIcons()
            .Where(m => TrayIconVisibilityPolicy.Resolve(TrayExeName(m.OwnerHwnd), perApp, newDefault) is var v
                        && v != TrayIconVisibility.Hidden && !(inlineShown && v == TrayIconVisibility.Shown))
            .ToList();

        for (var i = TrayIcons.Count - 1; i >= 0; i--)
        {
            var key = TrayIcons[i].Key;
            if (!models.Any(m => m.Key == key))
                TrayIcons.RemoveAt(i);
        }

        for (var targetIndex = 0; targetIndex < models.Count; targetIndex++)
        {
            var model = models[targetIndex];
            var existingIndex = -1;
            for (var j = 0; j < TrayIcons.Count; j++)
            {
                if (TrayIcons[j].Key == model.Key)
                {
                    existingIndex = j;
                    break;
                }
            }

            TrayIconViewModel vm;
            if (existingIndex >= 0)
            {
                vm = TrayIcons[existingIndex];
                if (existingIndex != targetIndex)
                    TrayIcons.Move(existingIndex, targetIndex);
            }
            else
            {
                vm = new TrayIconViewModel(model, TrayExeName(model.OwnerHwnd));
                TrayIcons.Insert(targetIndex, vm);
            }

            vm.Update(model, _trayService.GetIconImage);
        }

        HasTrayIcons = TrayIcons.Count > 0;
    }

    /// <summary>Doğrudan görünen simgeleri tepsi servisinden eşitler (sistem alanı yoksa liste boşalır ve bellek bırakılır).</summary>
    private void SyncVisibleTrayIcons()
    {
        if (_trayService is null || !SystemArea.ShowVisibleTray)
        {
            if (VisibleTrayIcons.Count > 0)
                VisibleTrayIcons.Clear();
            return;
        }

        var perApp = _settings.Dock.TrayAppVisibility ?? new ValueDictionary<TrayIconVisibility>();
        var newDefault = _settings.Dock.NewTrayIconVisibility;
        var models = _trayService.GetVisibleIcons()
            .Where(m => TrayIconVisibilityPolicy.Resolve(TrayExeName(m.OwnerHwnd), perApp, newDefault) == TrayIconVisibility.Shown)
            .ToList();

        for (var i = VisibleTrayIcons.Count - 1; i >= 0; i--)
        {
            var key = VisibleTrayIcons[i].Key;
            if (!models.Any(m => m.Key == key))
                VisibleTrayIcons.RemoveAt(i);
        }

        for (var targetIndex = 0; targetIndex < models.Count; targetIndex++)
        {
            var model = models[targetIndex];
            var existingIndex = -1;
            for (var j = 0; j < VisibleTrayIcons.Count; j++)
            {
                if (VisibleTrayIcons[j].Key == model.Key)
                {
                    existingIndex = j;
                    break;
                }
            }

            TrayIconViewModel vm;
            if (existingIndex >= 0)
            {
                vm = VisibleTrayIcons[existingIndex];
                if (existingIndex != targetIndex)
                    VisibleTrayIcons.Move(existingIndex, targetIndex);
            }
            else
            {
                vm = new TrayIconViewModel(model, TrayExeName(model.OwnerHwnd));
                VisibleTrayIcons.Insert(targetIndex, vm);
            }

            vm.Update(model, _trayService.GetIconImage);
        }
    }

    private readonly Dictionary<nint, string> _trayExeByOwner = [];

    private string TrayExeName(nint ownerHwnd)
    {
        if (!_trayExeByOwner.TryGetValue(ownerHwnd, out var name))
        {
            name = TrayAppNames.ForOwner(ownerHwnd);
            _trayExeByOwner[ownerHwnd] = name;
        }

        return name;
    }

    [RelayCommand]
    private void StartMenu()
    {
        _shellActionService.SendWinKey();
    }

    /// <summary>Tam genişlik "Ara" kutusu: Windows arama (Win+S).</summary>
    [RelayCommand]
    private void OpenSearch() => _shellActionService.OpenSearch();

    /// <summary>Tam genişlik "Görev görünümü" düğmesi: Win+Tab.</summary>
    [RelayCommand]
    private void OpenTaskView() => _shellActionService.OpenTaskView();

    /// <summary>Sağ tık menüsü (tam genişlik): Windows görev çubuğundaki "Görev Yöneticisi".</summary>
    [RelayCommand]
    private void OpenTaskManager() => _shellActionService.Launch("taskmgr.exe");

    [RelayCommand]
    private void SystemTray()
    {
        _shellActionService.ToggleSystemTray();
    }

    public static Action? OpenKoyMenuHandler { get; set; }

    [RelayCommand]
    private void OpenKoyMenu()
    {
        // Sağ alt Koy menüsü veya ayarlar
        if (OpenKoyMenuHandler is not null)
        {
            OpenKoyMenuHandler();
            return;
        }
        OpenSettings();
    }

    [RelayCommand]
    private static void OpenDownloads()
    {
        try
        {
            var downloadsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (Directory.Exists(downloadsPath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = downloadsPath,
                    UseShellExecute = true
                });
            }
        }
        catch
        {
            // İhmal et
        }
    }

    /// <summary>Dock müzik kapsülüne tıklanınca çentiği Müzik sayfasında açmak için dışarıya bildirilir (<see cref="DockFeature"/>).</summary>
    public Action? OpenNotchMusicRequested { get; set; }

    [RelayCommand]
    private void OpenNotchMusic()
    {
        OpenNotchMusicRequested?.Invoke();
    }

    [RelayCommand]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "RelayCommand")]
    private void OpenSettings()
    {
        KoyWindow.ShowInstance(2);
    }

    /// <summary>Dock'un ekranındaki DIP → piksel ölçeği (kaymalar tam piksele oturur).</summary>
    public double PixelScale => _currentMonitor?.DpiScaleY is > 0 and var s ? s : 1.0;

    public void SetMonitor(DisplayMonitor? monitor)
    {
        _currentMonitor = monitor;
        Graphite.SetPixelScale(PixelScale);
        RecomputeFit();
        EvaluatePosition(_lastContentWidth);
    }

    /// <summary>Tam genişlikte orta sütunun genişliği değişti (görünüm bildirir): simgeler sığacak biçimde yeniden boyutlanır.</summary>
    public void ReportCenterWidth(double width)
    {
        if (Math.Abs(width - _centerWidth) < 0.5)
            return;

        _centerWidth = width;
        RecomputeFit();
    }

    /// <summary>
    /// Çok uygulama açıkken simgeleri ekrana sığdırır (Core: DockFitMath). Kapsülde bütün yuvalar (Başlat, sağ düğmeler dahil)
    /// ItemSize ile ölçeklendiğinden hepsi hesaba girer; tam genişlikte yalnız orta sütundaki uygulamalar.
    /// En küçük simge 24 px; ondan sonra şerit kırpılır.
    /// </summary>
    private void RecomputeFit()
    {
        double icon;
        double maxWidth;
        var spacing = _settings.Dock.IconSpacingDip;
        var isVertical = IsVertical;

        if (_settings.Dock.Style == DockStyleMode.FullWidth)
        {
            if (_centerWidth <= 0)
                return;

            // Klasik Windows düzeninde Başlat, Ara, Görev görünümü (ve sol hizada pencere öğeleri) orta sütundadır: şerit kalanı alır.
            // 0.3 Grafit şeritte orta sütunda yalnız uygulama şeridi durur (Başlat solda, Ara/Görev görünümü yok).
            var leading = DockGraphite.Applies(_settings.Dock) ? 0.0 : TaskbarLayout.LeadingWidthDip(Taskbar);
            icon = DockFitMath.FitIconSize(_preferredIconSize, Items.Count, leading, _centerWidth, spacing);
            maxWidth = DockFitMath.StripMaxWidth(_centerWidth, leading);
        }
        else
        {
            var monitorDimension = isVertical
                ? (_currentMonitor?.HeightDip > 0 ? _currentMonitor.HeightDip : 1080.0)
                : (_currentMonitor?.WidthDip > 0 ? _currentMonitor.WidthDip : 1920.0);
            var available = monitorDimension - CapsuleWindowSideMargins;
            var right = RightSection;
            var otherSlots = (ShowStartButton ? 1 : 0) + (ShowFolders ? 1 : 0) + (ShowRecents ? 1 : 0)
                             + (right.ShowFullTray ? 1 : 0) + 1; // +1: Koy menüsü
            var fixedWidth = CapsulePaddingAndBorder + CapsuleSeparatorWidth
                             + (right.ShowFirstSeparator ? CapsuleSeparatorWidth : 0.0)
                             + (right.ShowSmallTray ? DockRightSection.SmallTrayWidthDip + 1.0 : 0.0);

            icon = DockFitMath.FitIconSize(_preferredIconSize, Items.Count + otherSlots, fixedWidth, available, spacing);
            maxWidth = DockFitMath.StripMaxWidth(available, fixedWidth + otherSlots * DockFitMath.SlotWidth(icon, spacing));
        }

        ItemsMaxWidth = maxWidth;
        IsStripClipped = Items.Count * DockFitMath.SlotWidth(icon, spacing) > maxWidth + 0.5;

        if (Math.Abs(icon - IconSize) < 0.01)
            return;

        IconSize = icon;
        ItemSize = DockFitMath.ItemSizeFor(icon);
        foreach (var entry in Items)
        {
            entry.IconSize = IconSize;
            entry.ItemSize = ItemSize;
        }
    }

    public void UpdateForegroundWindow(WindowRect bounds, bool isMaximized, bool isFullscreen = false)
    {
        _foregroundWindowBounds = bounds;
        _isForegroundWindowMaximized = isMaximized;
        _isForegroundWindowFullscreen = isFullscreen;
        EvaluatePosition(_lastContentWidth);
    }

    public void SetMouseAtBottom(bool atBottom)
    {
        if (_isMouseAtBottomEdge == atBottom)
            return;

        _isMouseAtBottomEdge = atBottom;

        if (atBottom && EffectiveProximity == DockProximityMode.Dodge)
        {
            _dodgeHoverTimer.Start();
        }
        else
        {
            _dodgeHoverTimer.Stop();
            EvaluatePosition(_lastContentWidth);
        }
    }

    public void SetShellFlyoutOpen(bool open)
    {
        if (_isShellFlyoutOpen == open)
            return;

        _isShellFlyoutOpen = open;
        EvaluatePosition(_lastContentWidth);
    }

    public void SetMouseOverDock(bool mouseOver)
    {
        _isMouseOverDock = mouseOver;
        EvaluatePosition(_lastContentWidth);
    }

    private void OnDodgeHoverTimerTick(object? sender, EventArgs e)
    {
        _dodgeHoverTimer.Stop();
        EvaluatePosition(_lastContentWidth);
    }

    // Aşağı yapış'ta yüzen ↔ yapışık geçişi 150 ms'den kısa sürerse uygulanmaz (Alt+Tab ara durakları dock'u zıplatıyordu).
    private readonly SnapDebounce _snapDebounce = new(TimeSpan.FromMilliseconds(150));
    private DockResolvedState? _stableResolved;
    private DispatcherTimer? _snapTimer;

    private static TimeSpan SnapClock => TimeSpan.FromSeconds(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);

    private DockResolvedState StabilizeSnap(DockResolvedState resolved)
    {
        if (resolved.IsFullWidth || resolved.IsHidden || EffectiveProximity != DockProximityMode.DockDown || _stableResolved is null)
        {
            _snapDebounce.Reset(resolved.IsSnapped);
            _snapTimer?.Stop();
            if (!resolved.IsHidden)
                _stableResolved = resolved;
            return resolved;
        }

        var effective = _snapDebounce.Update(resolved.IsSnapped, SnapClock);
        if (effective == resolved.IsSnapped)
        {
            _snapTimer?.Stop();
            _stableResolved = resolved;
            return resolved;
        }

        // Değişim bekliyor: önceki geometri korunur; kalan süre sonra tek atımlık zamanlayıcı yeniden değerlendirir.
        _snapTimer ??= new DispatcherTimer();
        _snapTimer.Stop();
        _snapTimer.Interval = _snapDebounce.Remaining(SnapClock) + TimeSpan.FromMilliseconds(10);
        _snapTimer.Tick -= OnSnapTimerTick;
        _snapTimer.Tick += OnSnapTimerTick;
        _snapTimer.Start();

        var s = _stableResolved;
        return resolved with
        {
            IsSnapped = s.IsSnapped,
            HeightDip = s.HeightDip,
            TopDip = s.TopDip,
            CornerRadiusTopLeft = s.CornerRadiusTopLeft,
            CornerRadiusTopRight = s.CornerRadiusTopRight,
            CornerRadiusBottomRight = s.CornerRadiusBottomRight,
            CornerRadiusBottomLeft = s.CornerRadiusBottomLeft
        };
    }

    private void OnSnapTimerTick(object? sender, EventArgs e)
    {
        _snapTimer?.Stop();
        if (!_disposed)
            EvaluatePosition(_lastContentWidth);
    }

    public void EvaluatePosition(double contentWidth)
    {
        if (contentWidth > 0)
            _lastContentWidth = contentWidth;

        var hasOpenFolder = Items.OfType<DockFolderViewModel>().Any(f => f.IsFolderPanelOpen);
        var effectiveMouseOver = _isMouseOverDock || _isMouseOverPopup || _isShellFlyoutOpen || IsPreviewPopupOpen || IsTrayPopupOpen || IsRecentsOpen || DockContextMenuManager.HasActiveMenu || hasOpenFolder;

        var resolved = DockPositionResolver.Resolve(
            _currentMonitor,
            _settings.Dock.Style,
            EffectiveProximity,
            _lastContentWidth,
            _foregroundWindowBounds,
            _isForegroundWindowMaximized,
            _isMouseAtBottomEdge,
            effectiveMouseOver,
            _isForegroundWindowFullscreen,
            _settings.Dock.HideInFullscreen,
            _settings.Dock.EdgeReveal,
            _settings.Dock.Edge,
            _settings.Dock.LengthPercent,
            _settings.Dock.EdgeOffsetDip,
            _settings.Dock.InnerPaddingDip,
            DockGraphite.FullWidthHeight(_settings.Dock),
            DockGraphite.SnappedHeight(_settings.Dock));

        resolved = StabilizeSnap(resolved);

        // Boşluk, köşe, görünürlük, kayma hedefi ve fare izleme kararı Core'da (DockPresentationPolicy).
        var decision = DockPresentationPolicy.Decide(new DockPresentationInput(
            resolved, Edge, EffectiveProximity,
            _settings.Dock.HideInFullscreen, _settings.Dock.HiddenEdgeLine, _settings.Dock.EdgeOffsetDip,
            _isForegroundWindowFullscreen, _isMouseAtBottomEdge,
            _visibilityController?.IsVisible,
            Graphite.SnappedHeightDip));

        IsFullWidthMode = resolved.IsFullWidth;
        IsSnapped = resolved.IsSnapped;
        IsHandleVisible = resolved.IsHandleVisible;
        DockHeight = IsVertical ? resolved.WidthDip : resolved.HeightDip;
        CapsuleWidth = IsVertical ? DockHeight : double.NaN;
        CapsuleHeight = IsVertical ? double.NaN : DockHeight;
        DockMargin = new Thickness(decision.Margin.Left, decision.Margin.Top, decision.Margin.Right, decision.Margin.Bottom);
        CapsuleCornerRadius = new CornerRadius(decision.Corners.TopLeft, decision.Corners.TopRight,
            decision.Corners.BottomRight, decision.Corners.BottomLeft);

        var shouldShow = decision.ShouldShow;
        IsVisible = shouldShow;
        IsEdgeLineVisible = decision.IsEdgeLineVisible;
        Status?.SetActive(shouldShow);
        Weather?.SetActive(shouldShow);
        SyncClockTimer();
        SyncBatteryText();

        if (decision.NeedsEdgeWatch != NeedsEdgeWatch)
        {
            NeedsEdgeWatch = decision.NeedsEdgeWatch;
            EdgeWatchChanged?.Invoke(this, EventArgs.Empty);
        }

        var targetX = decision.TargetX;
        var targetY = decision.TargetY;
        var targetOpacity = decision.TargetOpacity;

        if (ReduceMotion)
        {
            _translateXSpring.SnapTo(targetX);
            _translateYSpring.SnapTo(targetY);
            _opacitySpring.SnapTo(targetOpacity);
        }
        else
        {
            _translateXSpring.Target = targetX;
            _translateYSpring.Target = targetY;
            _opacitySpring.Target = targetOpacity;
        }

        // Fare girişi/çıkışı ve ön plan değişimi bu yoldan sık geçer: hedef değişmediyse kare döngüsü boşuna bağlanmaz.
        if (!_translateXSpring.IsAtRest || !_translateYSpring.IsAtRest || !_opacitySpring.IsAtRest)
        {
            _isAnimating = true;
            AnimationNeeded?.Invoke(this, EventArgs.Empty);
        }

        RequestReposition?.Invoke();
    }

    // DWM Canlı Önizleme Tetikleyicisi
    public void OnItemMouseEnter(DockItemViewModel item, UIElement element)
    {
        _previewCloseTimer.Stop();

        if (!_settings.Dock.ThumbnailPreview || !item.HasOpenWindows)
        {
            _thumbnailHoverTimer.Stop();
            IsPreviewPopupOpen = false;
            PreviewItem = null;
            _pendingPreviewItem = null;
            return;
        }

        _pendingPreviewItem = item;
        PreviewPlacementTarget = element;

        // Önizleme kutucuğu halihazırda açıksa başka simgeye geçişte hemen güncelle ve yeniden konumlandır
        if (IsPreviewPopupOpen)
        {
            _thumbnailHoverTimer.Stop();
            PreviewItem = item;
            // WPF Popup PlacementTarget değiştiğinde HWND konumunu güncellemesi için IsOpen tazelenir
            IsPreviewPopupOpen = false;
            IsPreviewPopupOpen = true;
            return;
        }

        _thumbnailHoverTimer.Stop();
        _thumbnailHoverTimer.Start();
    }

    /// <summary>
    /// Sol tık "önizlemeleri göster" iken: bekleme olmadan önizleme kutucuğunu açar. Önizleme kapalıysa ya da
    /// açık pencere yoksa false döner (çağıran varsayılan tık eylemine düşer).
    /// </summary>
    public bool TryShowPreviewNow(DockItemViewModel item, UIElement element)
    {
        if (!_settings.Dock.ThumbnailPreview || !item.HasOpenWindows)
            return false;

        _thumbnailHoverTimer.Stop();
        _previewCloseTimer.Stop();
        _pendingPreviewItem = item;
        PreviewPlacementTarget = element;
        PreviewItem = item;
        // PlacementTarget değişince HWND konumunu güncellemesi için IsOpen tazelenir (OnItemMouseEnter ile aynı).
        IsPreviewPopupOpen = false;
        IsPreviewPopupOpen = true;
        return true;
    }

    public void OnItemMouseLeave()
    {
        _thumbnailHoverTimer.Stop();
        _pendingPreviewItem = null;

        if (IsPreviewPopupOpen)
        {
            _previewCloseTimer.Stop();
            _previewCloseTimer.Start();
        }
        else
        {
            PreviewItem = null;
        }
    }

    public void OnPopupMouseEnter()
    {
        _isMouseOverPopup = true;
        _previewCloseTimer.Stop();
        EvaluatePosition(_lastContentWidth);
    }

    public void OnPopupMouseLeave()
    {
        _isMouseOverPopup = false;
        _previewCloseTimer.Stop();
        _previewCloseTimer.Start();
    }

    private void OnPreviewCloseTimerTick(object? sender, EventArgs e)
    {
        _previewCloseTimer.Stop();
        _isMouseOverPopup = false;
        IsPreviewPopupOpen = false;
        PreviewItem = null;
        _pendingPreviewItem = null;
        EvaluatePosition(_lastContentWidth);
    }

    public void ClosePreviewNow()
    {
        _thumbnailHoverTimer.Stop();
        _previewCloseTimer.Stop();
        _pendingPreviewItem = null;
        _isMouseOverPopup = false;
        IsPreviewPopupOpen = false;
        PreviewItem = null;
        EvaluatePosition(_lastContentWidth);
    }

    private void OnThumbnailTimerTick(object? sender, EventArgs e)
    {
        _thumbnailHoverTimer.Stop();
        if (_pendingPreviewItem is not null && _pendingPreviewItem.HasOpenWindows)
        {
            PreviewItem = _pendingPreviewItem;
            IsPreviewPopupOpen = true;
        }
    }

    public void OnItemHover(int hoveredIndex)
    {
        if (!MagnificationEnabled || ReduceMotion)
            return;

        // Tepe büyüme çubuğun yüksekliğine göre sınırlanır (48 px çubukta öğe taşmaz); komşu yarısı kadar büyür.
        var peak = DockFitMath.HoverPeakScale(DockHeight, ItemSize);
        var neighbor = 1.0 + (peak - 1.0) * 0.5;
        // Büyütme animasyonu anahtarı kapalıysa büyüme yine olur ama yaysız, tek karede (issue #79).
        var animate = MagnifyAnimates;

        for (var i = 0; i < Items.Count; i++)
        {
            var dist = Math.Abs(i - hoveredIndex);
            var targetScale = dist switch
            {
                0 => peak,
                1 => neighbor,
                _ => 1.0
            };
            if (animate)
                Items[i].SetTargetScale(targetScale);
            else
                Items[i].SnapScale(targetScale);
        }

        _isAnimating = true;
        AnimationNeeded?.Invoke(this, EventArgs.Empty);
    }

    // Sabitli uygulamaları sürükleyerek sıralama: görsel kayma yaylarla, bırakınca sıra Core'da kalıcı yazılır.
    private bool _isReordering;

    /// <summary>Sürükleme sürüyor: büyütme ve önizleme susar, imleç öğeyi izler.</summary>
    public bool IsReordering => _isReordering;

    /// <summary>Öğe sürüklenebilir mi: sabitli, sıralama destekleniyor ve en az iki sabitli var.</summary>
    public bool CanStartReorder(DockEntryViewModel item)
        => item.IsPinned && _controller.CanReorderPinned && Items.Count(i => i.IsPinned) > 1;

    public int PinnedCount => Items.Count(i => i.IsPinned);

    /// <summary>
    /// Sürükleme yuvaları: şeridin başından son sabitli ya da ek öğeye kadar. Sabitsiz çalışan simgeler ve ötesi
    /// hedef olamaz; ek öğelerin arasına da bırakılabilir.
    /// </summary>
    private int LastDragIndex()
    {
        for (var i = Items.Count - 1; i >= 0; i--)
        {
            if (Items[i].IsPinned || Items[i] is DockExtraViewModel)
                return i;
        }
        return -1;
    }

    /// <summary>Yalnız sabitli uygulama ya da klasör bir klasör hedefi olabilir (ek öğe ve çalışan simge olamaz).</summary>
    private bool IsMergeTargetAt(int index) =>
        index >= 0 && index < Items.Count && Items[index].IsPinned && Items[index] is DockItemViewModel or DockFolderViewModel;

    /// <summary>İmleç konumundan sürükleme kararı (Core: <see cref="DockReorderMath.Evaluate"/>). Sürüklenen klasörse hiçbir yuva birleştirme hedefi değildir.</summary>
    public DockDragPlan EvaluateDrag(DockEntryViewModel dragged, int originalIndex, double dragOffset, IReadOnlyList<double> widths)
    {
        var canMerge = dragged is DockItemViewModel;
        return DockReorderMath.Evaluate(originalIndex, dragOffset, widths, 0, Math.Max(LastDragIndex(), originalIndex),
            index => canMerge && IsMergeTargetAt(index));
    }

    /// <summary>Sürükleme için imleç ofsetinin sınırları (merkez en çok ilk ve son sürükleme yuvasına kadar).</summary>
    public (double Min, double Max) DragOffsetRange(int originalIndex, IReadOnlyList<double> widths) =>
        DockReorderMath.OffsetRange(widths, originalIndex, 0, Math.Max(LastDragIndex(), originalIndex));

    public void BeginReorder()
    {
        _isReordering = true;
        ClosePreviewNow();
        OnHoverEnded();
    }

    /// <summary>Sürükleme sırasında: öğe imleci izler, aradakiler <paramref name="shiftTarget"/>'a göre bir yuva kayar.</summary>
    public void UpdateReorder(DockEntryViewModel dragged, int originalIndex, double dragOffset, int shiftTarget, double slotWidth)
    {
        dragged.SnapOffset(dragOffset);

        var shifted = DockReorderMath.ShiftedIndices(originalIndex, shiftTarget).ToHashSet();
        for (var i = 0; i < Items.Count; i++)
        {
            if (i == originalIndex)
                continue;

            // Yalnız sürükleme yuvalarındaki öğeler kayar (çalışan simgeler ve ötesi yerinde).
            Items[i].SetTargetOffset(shifted.Contains(i) ? DockReorderMath.ShiftFor(i, originalIndex, shiftTarget, slotWidth) : 0);
        }

        _isAnimating = true;
        AnimationNeeded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Bırakıldı. Sıra değiştiyse koleksiyon hemen yeni sıraya taşınır ve her öğenin ekrandaki konumu korunacak biçimde
    /// kayması ayarlanır; sonra yay sıfıra çeker (zıplama olmaz). Sıra kalıcı yazılır.
    /// </summary>
    public void CommitReorder(DockEntryViewModel dragged, int originalIndex, int target, IReadOnlyList<double> widths)
    {
        _isReordering = false;

        if (target == originalIndex)
        {
            foreach (var item in Items)
                item.SetTargetOffset(0);
        }
        else
        {
            // Bırakma anındaki ekran konumları korunur: her öğenin ofseti yeni yuvasına göre yeniden hesaplanır.
            var offsets = DockReorderMath.CommitOffsets(widths, Items.Select(i => i.OffsetX).ToList(), originalIndex, target);

            Items.Move(originalIndex, target);

            for (var i = 0; i < Items.Count; i++)
            {
                Items[i].SnapOffset(offsets[i]);
                Items[i].SetTargetOffset(0);
            }

            if (_hasExtras)
            {
                PersistStripOrder();
            }
            else if (dragged is DockItemViewModel itemVm)
            {
                _controller.MovePinned(itemVm.Model.Id, target);
            }
            else if (dragged is DockFolderViewModel folderVm)
            {
                var newOrder = PinnedOrder.Move(_settings.DockItems.PinnedOrder, folderVm.Id, target);
                DockFeature.SavePinnedOrder(newOrder, _settings.DockItems.Folders, _settings);
            }
        }

        _isAnimating = true;
        AnimationNeeded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Ek öğeli düzende sürükleme sonrası: şeritteki yeni sıradan düzen (Items) ve PinnedOrder türetilip tek yazmada kaydedilir.
    /// Eşleşmeyen bir öğe çıkarsa (sürükleme sırasında şerit yenilendi) yazılmaz, şerit kayıttan yeniden kurulur.
    /// </summary>
    private void PersistStripOrder()
    {
        var layout = DockItemLayout.Merge(
            DockItemRules.Resolve(_settings.DockItems.Items, _settings.DockItems.PinnedOrder ?? []), _effectiveOrder);

        var visible = new List<int>();
        foreach (var entry in Items)
        {
            if (entry is DockExtraViewModel extra)
            {
                if (extra.LayoutIndex < 0 || extra.LayoutIndex >= layout.Count || layout[extra.LayoutIndex].Kind != extra.Kind)
                {
                    UpdateItems();
                    return;
                }
                visible.Add(extra.LayoutIndex);
            }
            else if (entry.IsPinned)
            {
                var token = entry is DockFolderViewModel ? entry.Id : PinnedOrder.IdOf(entry.Id);
                var index = -1;
                for (var i = 0; i < layout.Count; i++)
                {
                    if (string.Equals(DockItemLayout.TokenOf(layout[i]), token, StringComparison.OrdinalIgnoreCase))
                    {
                        index = i;
                        break;
                    }
                }
                if (index < 0)
                {
                    UpdateItems();
                    return;
                }
                visible.Add(index);
            }
        }

        var next = DockItemLayout.Reorder(layout, visible);
        var order = DockItemLayout.ToTokens(next);
        DockFeature.SavePinnedOrder(order, null, _settings, DockItemLayout.ToStoredEntries(next));
        _controller.SyncPinnedOrder(order);
        UpdateItems();
    }

    /// <summary>
    /// Klasör işlemlerinden sonra sırayı ve klasörleri kaydeder. Ek öğeli düzende Items da yeni sıraya uyarlanır
    /// (ek öğeler yerinde kalır) ve üç kayıt tek yazmada değişir.
    /// </summary>
    private void SaveOrderAndFolders(List<string> order, List<DockFolder> folders)
    {
        var specs = DockItemRules.Resolve(_settings.DockItems.Items, _settings.DockItems.PinnedOrder ?? []);
        IReadOnlyList<DockItemEntry>? items = null;
        if (DockItemLayout.HasExtras(specs))
        {
            var layout = DockItemLayout.Merge(specs, _effectiveOrder);
            var next = DockItemLayout.Rebase(layout, order, _settings.DockItems.Folders ?? [], folders);
            items = DockItemLayout.ToStoredEntries(next);
        }

        DockFeature.SavePinnedOrder(order, folders, _settings, items);
    }

    /// <summary>
    /// Sürükleme bir klasöre bırakılarak bitti (birleştirme): sürükleme durumu kapanır ve bütün öğelerin kayması sıfırlanır.
    /// Birleştirme sırasında araya giren öğeler kaymış olabilir; sıfırlanmazsa sürüklenen uygulamanın eski yerinde boşluk kalır.
    /// </summary>
    public void FinishMerge()
    {
        _isReordering = false;
        foreach (var item in Items)
        {
            item.SnapOffset(0);
            item.SetTargetOffset(0);
        }

        _isAnimating = true;
        AnimationNeeded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Sürükleme yarıda kesildi (yakalama kaybı, Esc): her şey yerine döner.</summary>
    public void CancelReorder()
    {
        if (!_isReordering)
            return;

        _isReordering = false;
        foreach (var item in Items)
            item.SetTargetOffset(0);

        _isAnimating = true;
        AnimationNeeded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Öğeye basıldı / bırakıldı: simge içe çöker ve koyulaşır, bırakınca yayla geri gelir.</summary>
    public void SetEntryPressed(DockEntryViewModel entry, bool pressed)
    {
        if (entry.IsPressed == pressed)
            return;

        entry.SetPressed(pressed, animate: !ReduceMotion);
        _isAnimating = true;
        AnimationNeeded?.Invoke(this, EventArgs.Empty);
    }

    public void OnHoverEnded()
    {
        var animate = MagnifyAnimates;
        for (var i = 0; i < Items.Count; i++)
        {
            if (!animate)
                Items[i].SnapScale(1.0);
            else
                Items[i].SetTargetScale(1.0);
        }

        _isAnimating = true;
        AnimationNeeded?.Invoke(this, EventArgs.Empty);
    }

    public void UpdateSprings(double deltaSeconds)
    {
        if (!_isAnimating)
            return;

        deltaSeconds *= TimeScale;

        var txMoving = _translateXSpring.Step(deltaSeconds);
        var tyMoving = _translateYSpring.Step(deltaSeconds);
        var oMoving = _opacitySpring.Step(deltaSeconds);

        // Tam piksele oturur: yazılımla çizimde kesirli kayma bütün şeridi her karede yeniden örnekletiyordu.
        TranslationX = PixelSnap.Round(_translateXSpring.Value, PixelScale);
        TranslationY = PixelSnap.Round(_translateYSpring.Value, PixelScale);
        Opacity = Math.Clamp(_opacitySpring.Value, 0.0, 1.0);

        var scaleMoving = false;
        foreach (var item in Items)
        {
            if (item.StepScale(deltaSeconds))
                scaleMoving = true;
            if (item.StepOffset(deltaSeconds))
                scaleMoving = true;
            if (item.StepPress(deltaSeconds))
                scaleMoving = true;
        }

        if (Graphite.Step(deltaSeconds))
            scaleMoving = true;

        if (!txMoving && !tyMoving && !oMoving && !scaleMoving)
        {
            _isAnimating = false;
            AnimationStopped?.Invoke(this, EventArgs.Empty);
        }
    }

    #region Dock Klasörleri İşlemleri

    public void DissolveFolder(DockFolderViewModel folderVm)
    {
        var (order, folders) = DockFolders.Dissolve(_settings.DockItems.PinnedOrder, _settings.DockItems.Folders, folderVm.Folder.Id);
        SaveOrderAndFolders(order, folders);
        UpdateItems();
    }

    public void RenameFolder(DockFolderViewModel folderVm, string newName)
    {
        var folders = DockFolders.Rename(_settings.DockItems.Folders, folderVm.Folder.Id, newName);
        DockFeature.SavePinnedOrder(_settings.DockItems.PinnedOrder, folders, _settings);
        folderVm.Title = newName;
    }

    public void RemoveAppFromFolder(string folderId, string itemId, int insertIndex)
    {
        if (insertIndex < 0)
        {
            var folderToken = PinnedOrder.ToFolderToken(PinnedOrder.ExtractFolderId(folderId));
            var fIdx = _settings.DockItems.PinnedOrder.FindIndex(x => string.Equals(x, folderToken, StringComparison.OrdinalIgnoreCase));
            insertIndex = fIdx >= 0 ? fIdx + 1 : _settings.DockItems.PinnedOrder.Count;
        }

        var (order, folders) = DockFolders.RemoveFromFolder(_settings.DockItems.PinnedOrder, _settings.DockItems.Folders, folderId, itemId, insertIndex);
        SaveOrderAndFolders(order, folders);
        UpdateItems();
    }

    public void CreateFolderFromDrop(string draggedId, string targetId)
    {
        var defaultName = DockFolders.NextDefaultName(_settings.DockItems.Folders, Resources.Strings.Get("DockFolder"));
        var (order, folders) = DockFolders.CreateFromDrop(_settings.DockItems.PinnedOrder, _settings.DockItems.Folders, draggedId, targetId, defaultName);
        SaveOrderAndFolders(order, folders);
        UpdateItems();
    }

    public void AddAppToFolder(string draggedId, string folderId)
    {
        var (order, folders) = DockFolders.AddToFolder(_settings.DockItems.PinnedOrder, _settings.DockItems.Folders, draggedId, folderId);
        SaveOrderAndFolders(order, folders);
        UpdateItems();
    }

    #endregion

    private DockItemViewModel NewItemViewModel(DockItem model)
    {
        var vm = new DockItemViewModel(model, _controller)
        {
            IconSize = IconSize,
            ItemSize = ItemSize,
            Presentation = _presentation
        };
        AttachAppIcon(vm);
        return vm;
    }

    private void UpdateItems()
    {
        Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            // Hangi simge, hangi sırayla, hangileri klasörde: karar Core'da (DockEntryPlanner). Burada plan,
            // var olan görünümlerle eşlenir (varsa güncellenir, yoksa üretilir).
            var plan = DockEntryPlanner.Plan(
                VisibleModels(),
                _settings.DockItems.PinnedOrder ?? [],
                _settings.DockItems.Folders ?? []);
            _effectiveOrder = [.. plan.EffectiveOrder];

            var desiredEntries = new List<DockEntryViewModel>();
            foreach (var planned in plan.Entries)
            {
                switch (planned)
                {
                    case PlannedFolder pf:
                    {
                        var folderItems = pf.Members.Select(member => NewItemViewModel(member.Model)).ToList();
                        var existingFolder = Items.OfType<DockFolderViewModel>().FirstOrDefault(f => string.Equals(f.Folder.Id, pf.Folder.Id, StringComparison.OrdinalIgnoreCase));
                        if (existingFolder is not null)
                        {
                            existingFolder.IconSize = IconSize;
                            existingFolder.ItemSize = ItemSize;
                            existingFolder.OwnerViewModel = this;
                            existingFolder.UpdateFolder(pf.Folder, folderItems);
                            desiredEntries.Add(existingFolder);
                        }
                        else
                        {
                            desiredEntries.Add(new DockFolderViewModel(pf.Folder, folderItems, this)
                            {
                                IconSize = IconSize,
                                ItemSize = ItemSize
                            });
                        }

                        break;
                    }
                    case PlannedItem pi:
                    {
                        var existingItem = Items.OfType<DockItemViewModel>().FirstOrDefault(i => string.Equals(i.Model.Id, pi.Model.Id, StringComparison.OrdinalIgnoreCase));
                        if (existingItem is not null)
                        {
                            existingItem.IconSize = IconSize;
                            existingItem.ItemSize = ItemSize;
                            existingItem.Update(pi.UpdateModel);
                            desiredEntries.Add(existingItem);
                        }
                        else
                        {
                            desiredEntries.Add(NewItemViewModel(pi.Model));
                        }

                        break;
                    }
                }
            }

            // Ek öğeler varsa şerit düzenine katılır (yoksa desiredEntries aynen kalır).
            desiredEntries = ComposeExtras(desiredEntries);

            // Koleksiyonu yerinde güncelle (çıkar / taşı / ekle işlemleri Core'da: DockListSync).
            foreach (var entry in desiredEntries)
                entry.IsVertical = IsVertical;

            foreach (var op in DockListSync.Plan(Items.Select(e => e.Id).ToList(), desiredEntries.Select(e => e.Id).ToList()))
            {
                switch (op.Kind)
                {
                    case DockListOpKind.Remove:
                        Items.RemoveAt(op.Index);
                        break;
                    case DockListOpKind.Move:
                        Items.Move(op.Index, op.ToIndex);
                        break;
                    case DockListOpKind.Insert:
                        Items.Insert(op.ToIndex, desiredEntries[op.ToIndex]);
                        break;
                    case DockListOpKind.Add:
                        Items.Add(desiredEntries[op.ToIndex]);
                        break;
                }
            }

            RecomputeFit();
            EvaluatePosition(_lastContentWidth);
            SyncClockTimer();
            SyncBatteryText();
        });
    }

    #region Ek öğeler

    /// <summary>
    /// Kayıtlı ek öğeleri uygulama/klasör girdileriyle birleştirir. Ek öğe yoksa girdiler değişmeden döner.
    /// Sabitlenmemiş çalışan uygulamalar son sabitli girdinin arkasına girer.
    /// </summary>
    private List<DockEntryViewModel> ComposeExtras(List<DockEntryViewModel> entries)
    {
        var specs = DockItemRules.Resolve(_settings.DockItems.Items, _settings.DockItems.PinnedOrder ?? []);
        _hasExtras = DockItemLayout.HasExtras(specs);
        if (!_hasExtras)
        {
            _layout = specs;
            SetBatteryPower(false);
            return entries;
        }

        var layout = DockItemLayout.Merge(specs, _effectiveOrder);
        _layout = layout;
        // Sistem alanı pili ve saati zaten çiziyorsa ek öğeleri ikinci kez çizilmez (kayıtlı düzenden silinmez).
        var systemArea = SystemArea;
        SetBatteryPower(layout.Any(i => i.Kind == DockItemKind.Battery && !DockSystemArea.HidesExtra(i.Kind, systemArea)));

        var pinned = new Dictionary<string, DockEntryViewModel>(StringComparer.OrdinalIgnoreCase);
        var running = new List<DockEntryViewModel>();
        foreach (var entry in entries)
        {
            if (entry.IsPinned)
                pinned.TryAdd(entry is DockFolderViewModel ? entry.Id : PinnedOrder.IdOf(entry.Id), entry);
            else
                running.Add(entry);
        }

        var result = new List<DockEntryViewModel>();
        var separators = 0;
        var spacers = 0;
        for (var i = 0; i < layout.Count; i++)
        {
            var spec = layout[i];
            var token = DockItemLayout.TokenOf(spec);
            if (token is not null)
            {
                if (pinned.TryGetValue(token, out var entry))
                    result.Add(entry);
                continue;
            }

            if (DockSystemArea.HidesExtra(spec.Kind, systemArea))
                continue;

            // Pili olmayan makinede pil öğesi şeritte yer tutmaz (kayıtlı düzende kalır).
            if (spec.Kind == DockItemKind.Battery && !(_power is { } power && DockBatteryPolicy.IsShown(power.HasBattery)))
                continue;

            var id = spec.Kind switch
            {
                DockItemKind.Separator => $"item:separator:{separators++}",
                DockItemKind.Spacer => $"item:spacer:{spacers++}",
                _ => $"item:{spec.Kind.ToString().ToLowerInvariant()}:{spec.Id}",
            };

            var extra = Items.OfType<DockExtraViewModel>().FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (extra is null)
                extra = new DockExtraViewModel(spec, id, i);
            else
                extra.Update(spec, i);

            extra.IconSize = IconSize;
            extra.ItemSize = ItemSize;
            extra.Title = ExtraTitle(spec);
            result.Add(extra);
        }

        var lastPinned = result.FindLastIndex(e => e.IsPinned);
        result.InsertRange(lastPinned + 1, running);
        return result;
    }

    private static string ExtraTitle(DockItemSpec spec) => spec.Kind switch
    {
        DockItemKind.Clock => Resources.Strings.Get("DockItemClock"),
        DockItemKind.Trash => Resources.Strings.Get("DockItemTrash"),
        DockItemKind.Battery => Resources.Strings.DockAddBattery,
        DockItemKind.Custom => DockCustomCommand.TryParse(spec.Command, out var launch)
            ? launch.Target
            : Resources.Strings.Get("DockItemCustom"),
        _ => string.Empty,
    };

    /// <summary>Ek öğeye tıklandı. Saat Bildirim Merkezi'ni (takvim), çöp kutusu Geri Dönüşüm Kutusu'nu, özel düğme hedefini açar.</summary>
    public void ActivateExtra(DockExtraViewModel extra)
    {
        ClosePreviewNow();
        switch (extra.Kind)
        {
            case DockItemKind.Clock:
                _shellActionService.OpenNotificationCenter();
                break;
            case DockItemKind.Battery:
                _shellActionService.Launch("ms-settings:batterysaver");
                break;
            case DockItemKind.Trash:
                // Boşaltma bu sürümde yok: yalnız kutuyu açar. Doluluk durumu için yoklama gerekeceğinden simge sabittir.
                _shellActionService.Launch("shell:RecycleBinFolder");
                break;
            case DockItemKind.Custom:
                // Komut güvenilmez: Core ayrıştırır, geçersizse hiçbir şey çalışmaz. Hedef ve bağımsız değişken ayrı geçer.
                if (DockCustomCommand.TryParse(extra.Spec.Command, out var launch))
                    _shellActionService.Launch(launch.Target, launch.Arguments);
                break;
        }
    }

    [RelayCommand]
    private void AddSeparator() => AddExtra(new DockItemSpec(DockItemKind.Separator, "", ""));

    [RelayCommand]
    private void AddSpacer() => AddExtra(new DockItemSpec(DockItemKind.Spacer, "", ""));

    [RelayCommand]
    private void AddClock() => AddExtra(new DockItemSpec(DockItemKind.Clock, nameof(DockItemKind.Clock), ""));

    [RelayCommand]
    private void AddBattery() => AddExtra(new DockItemSpec(DockItemKind.Battery, nameof(DockItemKind.Battery), ""));

    /// <summary>"Öğe ekle > Pil" menü girişi açık mı (<see cref="DockBatteryPolicy.CanAdd"/>). Menü açılırken yenilenir.</summary>
    [ObservableProperty]
    private bool _canAddBattery;

    /// <summary>Menü açılırken: pil var mı diye güç servisi kısa süre alınır (öğe yoksa kalıcı tutulmaz).</summary>
    public void RefreshCanAddBattery()
    {
        var present = _layout.Any(i => i.Kind == DockItemKind.Battery);
        var hasBattery = false;
        if (_power is not null)
            hasBattery = _power.HasBattery;
        else if (_acquirePower is not null)
        {
            try
            {
                hasBattery = _acquirePower().HasBattery;
            }
            catch
            {
                hasBattery = false;
            }
            finally
            {
                _releasePower?.Invoke();
            }
        }

        CanAddBattery = DockBatteryPolicy.CanAdd(hasBattery, present);
    }

    [RelayCommand]
    private void AddTrash() => AddExtra(new DockItemSpec(DockItemKind.Trash, nameof(DockItemKind.Trash), ""));

    [RelayCommand]
    private void AddCustom()
    {
        var command = DockCustomButtonPicker.PickCommand();
        if (command is not null)
            AddExtra(new DockItemSpec(DockItemKind.Custom, DockItemLayout.NewCustomId(), command));
    }

    private void AddExtra(DockItemSpec spec)
    {
        var current = DockItemLayout.Merge(
            DockItemRules.Resolve(_settings.DockItems.Items, _settings.DockItems.PinnedOrder ?? []),
            _effectiveOrder);
        SaveLayout(DockItemLayout.Add(current, spec));
    }

    public void RemoveExtra(DockExtraViewModel extra) =>
        SaveLayout(DockItemLayout.RemoveAt(_layout, extra.LayoutIndex));

    /// <summary>Ek öğeyi bir yuva sola (-1) ya da sağa (+1) kaydırır.</summary>
    public void MoveExtra(DockExtraViewModel extra, int delta) =>
        SaveLayout(DockItemRules.Move(_layout, extra.LayoutIndex, extra.LayoutIndex + delta));

    private void SaveLayout(IReadOnlyList<DockItemSpec> layout)
    {
        DockFeature.SaveItems(DockItemLayout.ToStoredEntries(layout), _settings);
        UpdateItems();
    }

    /// <summary>
    /// Saat zamanlayıcısı yalnız dock görünürken ve şeritte saat varken çalışır; dakika başına hizalı tek uyanma
    /// (saniye gösterilmez). Gizlenince durur (AGENTS #5).
    /// </summary>
    private void SyncClockTimer()
    {
        var clocks = Items.OfType<DockExtraViewModel>().Where(x => x.IsClock).ToList();
        if (_disposed || !IsVisible || clocks.Count == 0)
        {
            _clockTimer?.Stop();
            return;
        }

        if (_clockTimer is null)
        {
            _clockTimer = new DispatcherTimer(DispatcherPriority.Background);
            _clockTimer.Tick += OnClockTimerTick;
        }

        if (_clockTimer.IsEnabled)
        {
            foreach (var clock in clocks.Where(c => c.TimeText.Length == 0))
                ApplyClockText(clock, DateTime.Now);
            return;
        }

        OnClockTimerTick(null, EventArgs.Empty);
    }

    private void SetBatteryPower(bool needed)
    {
        if (needed && !_disposed && _power is null && _acquirePower is not null)
        {
            _power = _acquirePower();
            _power.PowerChanged += OnBatteryPowerChanged;
        }
        else if ((!needed || _disposed) && _power is not null)
        {
            _power.PowerChanged -= OnBatteryPowerChanged;
            _power = null;
            _releasePower?.Invoke();
        }
    }

    private void OnBatteryPowerChanged(object? sender, PowerChangedEventArgs e)
    {
        // WinRT güç olayları UI dışı thread'den gelir.
        Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            if (_disposed || _power is null)
                return;

            // Pil var/yok durumu değiştiyse öğe şeride girer ya da çıkar; yoksa yalnız görünürken metin tazelenir (AGENTS #5).
            if (_batteryInStrip != DockBatteryPolicy.IsShown(_power.HasBattery))
                UpdateItems();
            else
                SyncBatteryText();
        });
    }

    /// <summary>Pil öğesinin simge, yüzde ve ipucu metni. Dock gizliyken yazılmaz; görününce <see cref="EvaluatePosition"/> yeniler.</summary>
    private void SyncBatteryText()
    {
        var batteries = Items.OfType<DockExtraViewModel>().Where(x => x.IsBattery).ToList();
        _batteryInStrip = batteries.Count > 0;
        if (_power is null || batteries.Count == 0 || _disposed || !IsVisible)
            return;

        var display = _power.Display();
        var tooltip = BatteryText.Tooltip(display);
        foreach (var battery in batteries)
        {
            battery.Battery = display;
            battery.PercentText = display.PercentText;
            battery.IsLowBattery = display.Tone != BatteryTone.Normal;
            battery.Title = tooltip;
        }
    }

    private void OnClockTimerTick(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        foreach (var clock in Items.OfType<DockExtraViewModel>().Where(x => x.IsClock))
            ApplyClockText(clock, now);

        if (_clockTimer is null)
            return;

        _clockTimer.Interval = DockClockTick.DelayToNextMinute(now);
        _clockTimer.Start();
    }

    private static void ApplyClockText(DockExtraViewModel clock, DateTime now)
    {
        clock.TimeText = DockClockTick.FormatTime(now, System.Globalization.CultureInfo.CurrentCulture);
        clock.DateText = DockClockTick.FormatDate(now, System.Globalization.CultureInfo.CurrentCulture);
    }

    #endregion

    private void OnMediaChanged(object? sender, MediaInfo? info)
    {
        Application.Current?.Dispatcher.InvokeAsync(() => UpdateMediaInfo(info));
    }

    private void UpdateMediaInfo(MediaInfo? info)
    {
        if (info is null || !info.IsPlaying)
        {
            HasNowPlaying = false;
            OnPropertyChanged(nameof(ShowNowPlayingPill));
            NowPlayingTitle = Strings.NoMediaPlaying;
            NowPlayingArtist = "Koy";
            NowPlayingCover = null;
            _coverTracker.Reset();
            return;
        }

        HasNowPlaying = true;
        OnPropertyChanged(nameof(ShowNowPlayingPill));
        NowPlayingTitle = !string.IsNullOrWhiteSpace(info.Title) ? info.Title : Strings.Get("UnknownTrack");
        NowPlayingArtist = !string.IsNullOrWhiteSpace(info.Artist) ? info.Artist : Strings.Get("UnknownArtist");

        // Oynat/duraklat ve aynı albümün parçaları aynı kapağı getirir: yeniden çözülmez.
        if (!_coverTracker.HasChanged(info.Thumbnail))
            return;

        if (info.Thumbnail is { Length: > 0 })
        {
            try
            {
                using var ms = new MemoryStream(info.Thumbnail);
                var img = new BitmapImage();
                img.BeginInit();
                img.DecodePixelWidth = 28;
                img.StreamSource = ms;
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.EndInit();
                img.Freeze();
                NowPlayingCover = img;
            }
            catch
            {
                NowPlayingCover = null;
                _coverTracker.Reset();
            }
        }
        else
        {
            NowPlayingCover = null;
        }
    }

    private readonly Koy.Core.Media.CoverChangeTracker _coverTracker = new();

    private void OnControllerItemsChanged(object? sender, EventArgs e) => UpdateItems();
    private void OnFullscreenStateChanged(object? sender, bool isFullscreen) => EvaluatePosition(_lastContentWidth);
    private void OnVisibilityChanged(object? sender, VisibilityResult result)
    {
        // Medya peek zamanlayıcısı ThreadPool'dan tikler; EvaluatePosition pencereye dokunduğu için UI'a taşı.
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            EvaluatePosition(_lastContentWidth);
            return;
        }

        dispatcher.InvokeAsync(() =>
        {
            if (!_disposed)
                EvaluatePosition(_lastContentWidth);
        });
    }
    private void OnActiveMenuChanged(object? sender, EventArgs e) => EvaluatePosition(_lastContentWidth);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        MaterialState.Changed -= OnMaterialChanged;
        ThemeManager.Applied -= OnMaterialChanged;
        _thumbnailHoverTimer.Stop();
        _previewCloseTimer.Stop();
        _dodgeHoverTimer.Stop();
        _snapTimer?.Stop();
        SetBatteryPower(false);
        if (Status is not null && Weather is not null)
            Status.MinuteElapsed -= Weather.Request;
        Weather?.Dispose();
        Status?.Dispose();
        if (_clockTimer is not null)
        {
            _clockTimer.Stop();
            _clockTimer.Tick -= OnClockTimerTick;
        }

        DockContextMenuManager.ActiveMenuChanged -= OnActiveMenuChanged;

        _controller.ItemsChanged -= OnControllerItemsChanged;
        _controller.FullscreenStateChanged -= OnFullscreenStateChanged;

        if (_visibilityController is not null)
        {
            _visibilityController.Changed -= OnVisibilityChanged;
        }

        if (_mediaService is not null)
        {
            _mediaService.Changed -= OnMediaChanged;
        }

        if (_trayService is not null)
        {
            _trayService.IconsChanged -= OnTrayIconsChanged;
            _trayService = null;
        }

        _trayCloseTimer?.Stop();
        _trayClearTimer?.Stop();
        Graphite.Dispose();
    }
}
