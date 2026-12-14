using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Koy.Core.Dock;
using Koy.Core.Media;

namespace Koy.App.Features.Dock;

/// <summary>
/// 0.3 Grafit Ada dock'unun görünüm durumu (<see cref="DockViewModel"/>'in alt modeli; büyük ViewModel büyütülmez).
/// Hangi yüzeyin çizileceği (bugünkü kapsül/çubuk ya da Grafit ada/şerit), karo ölçüleri, kapak sızıntısı, hover etiketi
/// ve simge hareketleri burada. Dikey tam genişlikte (<see cref="IsEnabled"/> false, <see cref="DockGraphite.Applies"/>)
/// hiçbir olaya abone olmaz, adım atmaz; bugünkü çubuk çizilir. Kararlar Core'da: <see cref="DockGraphite"/>.
/// </summary>
public sealed partial class DockGraphiteViewModel : ObservableObject, IDisposable
{
    private readonly DockViewModel _owner;
    private readonly HashSet<DockItemViewModel> _tracked = [];
    private DockGraphiteMotion? _hovered;
    private double _labelElapsed = -1;
    // Simgeden ayrıldıktan sonra etiketin kapanmasına kalan süre (sn); beklemiyorsa negatif.
    private double _labelCloseIn = -1;

    public DockGraphiteViewModel(DockViewModel owner, Koy.Core.Settings.DockSettings dock, int osBuild)
    {
        _owner = owner;
        IsEnabled = DockGraphite.Applies(dock);
        UsesTiles = dock.GraphiteTiles;
        UsesDepth = IsEnabled && DockGraphite.UsesDepth(osBuild) && !SystemParameters.HighContrast;
        FullWidthHeightDip = DockGraphite.FullWidthHeight(dock);
        SnappedHeightDip = DockGraphite.SnappedHeight(dock);
        if (!IsEnabled)
            return;

        var direction = DockGraphite.LiftDirection(dock.Edge);
        foreach (var motion in FixedMotions)
            motion.SetDirection(direction);

        _owner.PropertyChanged += OnOwnerPropertyChanged;
        _owner.Items.CollectionChanged += OnItemsChanged;
        SyncItems();
        UpdateGeometry();
        UpdateCover();
    }

    /// <summary>Grafit çiziliyor (bu kenar/stil için tasarım var; dikey tam genişlikte yok).</summary>
    public bool IsEnabled { get; }

    /// <summary>"Grup karoları": açık D2 (her grup kabarık karoda), kapalı D1 (tek ada, gruplar oyuk çizgiyle ayrılır).</summary>
    public bool UsesTiles { get; }

    /// <summary>Işık, gölge çizgisi ve kapak sızıntısı (Windows 11); Windows 10 ve yüksek karşıtlıkta düz renk.</summary>
    public bool UsesDepth { get; }

    /// <summary>Tam genişlik şeridin kalınlığı (DIP): Grafit'te 44, bugün 48.</summary>
    public double FullWidthHeightDip { get; }

    /// <summary>Yapışık ada kalınlığı (DIP): Grafit'te 60 (küçülmez), bugünkü kapsülde 46. AppBar payı bununla ayrılır.</summary>
    public double SnappedHeightDip { get; }

    // ---- Hangi yüzey ----

    public bool ShowClassicCapsule => !IsEnabled && !_owner.IsFullWidthMode;
    public bool ShowClassicFullWidth => !IsEnabled && _owner.IsFullWidthMode;
    public bool ShowIsland => IsEnabled && !_owner.IsFullWidthMode;
    public bool ShowBar => IsEnabled && _owner.IsFullWidthMode;

    // ---- Ölçüler (tasarım: yüzen 60 / karo 50 / yuva 38; tam genişlik 44 / karo 34 / yuva 30) ----

    /// <summary>Karonun kalınlığı (DIP): adanın 5 DIP iç boşluğu düşülür.</summary>
    [ObservableProperty]
    private double _tileThickness = 50;

    [ObservableProperty]
    private CornerRadius _islandCorner = new(30);

    /// <summary>
    /// Adanın pencere içindeki boşluğu: yanlarda bugünkü kapsül payı, kenara dönük tarafta yalnız 2 DIP gölge çizgisi payı
    /// (yapışıkken 0). Pencere kenardan 10 DIP uzakta: ada 12'de, gölge çizgisi 10–12 arasında görünür.
    /// </summary>
    [ObservableProperty]
    private Thickness _islandMargin = new(12, 12, 12, DockGraphite.IslandShadowDip);

    [ObservableProperty]
    private CornerRadius _tileCorner = new(25);

    /// <summary>Uygulama yuvası ve simgesi (DIP). Yüzen adada kullanıcının simge boyu, tam genişlikte şerit ölçüsü.</summary>
    [ObservableProperty]
    private double _slotSize = 38;

    [ObservableProperty]
    private double _iconPixels = 28;

    [ObservableProperty]
    private double _startIconSize = 30;

    /// <summary>Adanın iç boşluğu: D2'de karolar kenardan 5, D1'de simgeler 10 içeride.</summary>
    public Thickness IslandPadding => UsesTiles
        ? new Thickness(5)
        : (_owner.IsVertical ? new Thickness(0, 10, 0, 10) : new Thickness(10, 0, 10, 0));

    /// <summary>Karo içi boşluk (D2: 8, D1: yok).</summary>
    public Thickness TilePadding => !UsesTiles ? new Thickness(0)
        : _owner.IsFullWidthMode ? new Thickness(5, 0, 5, 0)
        : _owner.IsVertical ? new Thickness(0, 8, 0, 8) : new Thickness(8, 0, 8, 0);

    /// <summary>Gruplar arası boşluk (D2: 6, D1: oyuk çizginin iki yanında 8).</summary>
    public Thickness GroupMargin => _owner.IsVertical
        ? new Thickness(0, UsesTiles ? 3 : 8, 0, UsesTiles ? 3 : 8)
        : new Thickness(UsesTiles ? 3 : 8, 0, UsesTiles ? 3 : 8, 0);

    /// <summary>Başlat, klasörler ve son kullanılanlar karosu var mı; tepsi düğmesi görünür mü.</summary>
    public bool ShowPlaces => _owner.ShowFolders || _owner.ShowRecents;
    public bool ShowTray => _owner.ShowFullTray || _owner.ShowSmallTray;

    /// <summary>Tepsi okunun yuvarlak düğmesi: yüzende 30, tam genişlikte 28 DIP.</summary>
    public double TraySize => _owner.IsFullWidthMode ? 28 : 30;
    public CornerRadius TrayCorner => new(TraySize / 2);

    /// <summary>Yuvalar arası boşluk: yüzen 6, tam genişlik 4 (her yanda yarısı).</summary>
    public Thickness SlotMargin => _owner.IsFullWidthMode ? new Thickness(2, 0, 2, 0) : (_owner.IsVertical ? new Thickness(0, 3, 0, 3) : new Thickness(3, 0, 3, 0));

    /// <summary>Gösterge yuvanın altında, karonun içinde: yüzende 3 DIP aşağıda, tam genişlikte yuvanın dibinde.</summary>
    public Thickness IndicatorMargin => _owner.IsFullWidthMode ? new Thickness(0, 0, 0, -1) : new Thickness(0, 0, 0, -6);

    /// <summary>Tam genişlikte etkin uygulamanın adı ve hapı gösterilir.</summary>
    public bool ShowsActiveName => _owner.IsFullWidthMode;

    private void UpdateGeometry()
    {
        var full = _owner.IsFullWidthMode;
        var thickness = full ? FullWidthHeightDip : _owner.DockHeight;
        if (double.IsNaN(thickness) || thickness <= 0)
            thickness = full ? FullWidthHeightDip : DockPositionResolver.FloatingHeightDip;

        TileThickness = Math.Max(24, thickness - 10);
        var m = _owner.DockMargin;
        var edgeGap = _owner.IsSnapped ? 0 : DockGraphite.IslandShadowDip;
        IslandMargin = _owner.Edge switch
        {
            DockEdge.Top => new Thickness(m.Left, edgeGap, m.Right, m.Bottom),
            DockEdge.Left => new Thickness(edgeGap, m.Top, m.Right, m.Bottom),
            DockEdge.Right => new Thickness(m.Left, m.Top, edgeGap, m.Bottom),
            _ => new Thickness(m.Left, m.Top, m.Right, edgeGap),
        };
        var r = thickness / 2;
        var c = _owner.CapsuleCornerRadius;
        IslandCorner = full ? new CornerRadius(0) : new CornerRadius(c.TopLeft > 0 ? r : 0, c.TopRight > 0 ? r : 0, c.BottomRight > 0 ? r : 0, c.BottomLeft > 0 ? r : 0);
        TileCorner = new CornerRadius(TileThickness / 2);
        SlotSize = full ? 34 : Math.Min(_owner.ItemSize, TileThickness - 8);
        IconPixels = full ? 24 : Math.Min(_owner.IconSize, SlotSize - 6);
        StartIconSize = full ? 24 : UsesTiles ? Math.Round(TileThickness * 0.6) : Math.Min(32, SlotSize - 6);
        OnPropertyChanged(nameof(SlotMargin));
        OnPropertyChanged(nameof(IndicatorMargin));
        OnPropertyChanged(nameof(ShowsActiveName));
    }

    // ---- Kapak sızıntısı (müzik alanı) ----

    /// <summary>Müzik karosunda kapak renginin durgun radyal sızıntısı; kapak gri ya da Windows 10'da şeffaf.</summary>
    [ObservableProperty]
    private Brush _coverLeak = Brushes.Transparent;

    /// <summary>Müzik çubuklarının rengi: kapaktan, yoksa ikincil metin rengi.</summary>
    [ObservableProperty]
    private Brush? _coverAccent;

    public bool HasCoverAccent => CoverAccent is not null;

    private void UpdateCover()
    {
        var color = SampleCover(_owner.NowPlayingCover);
        CoverAccent = color is { } c ? Frozen(new SolidColorBrush(c)) : null;
        OnPropertyChanged(nameof(HasCoverAccent));
        if (color is not { } leak || !UsesDepth)
        {
            CoverLeak = Brushes.Transparent;
            return;
        }

        // Tasarım: radial-gradient(72% 145% at 14% 50%, kapak %22 → %9 → saydam %85).
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.14, 0.5),
            GradientOrigin = new Point(0.14, 0.5),
            RadiusX = 0.72,
            RadiusY = 1.45,
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x38, leak.R, leak.G, leak.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x17, leak.R, leak.G, leak.B), 0.5));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, leak.R, leak.G, leak.B), 0.85));
        CoverLeak = Frozen(brush);
    }

    // Kapağın canlı vurgu rengi (müzik kartıyla aynı çıkarıcı); gri kapakta null.
    private static Color? SampleCover(ImageSource? cover)
    {
        if (cover is not BitmapSource source)
            return null;

        try
        {
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var stride = bgra.PixelWidth * 4;
            var pixels = new byte[stride * bgra.PixelHeight];
            bgra.CopyPixels(pixels, stride, 0);
            var palette = CoverPaletteExtractor.Extract(pixels, bgra.PixelWidth, bgra.PixelHeight, stride);
            return palette is null ? null : Color.FromRgb(palette.Spectrum.R, palette.Spectrum.G, palette.Spectrum.B);
        }
        catch
        {
            return null;
        }
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    // ---- Sabit düğmelerin hareketi ----

    public DockGraphiteMotion StartMotion { get; } = new();
    public DockGraphiteMotion MusicMotion { get; } = new();
    public DockGraphiteMotion DownloadsMotion { get; } = new();
    public DockGraphiteMotion RecentsMotion { get; } = new();
    public DockGraphiteMotion TrayMotion { get; } = new();
    public DockGraphiteMotion KoyMotion { get; } = new();

    private double _pixelScale = 1;

    /// <summary>Ekran ölçeği değişti (dock başka ekrana geçti): bütün yükselmeler o ölçeğin tam pikseline oturur.</summary>
    public void SetPixelScale(double scale)
    {
        _pixelScale = scale > 0 ? scale : 1;
        foreach (var motion in FixedMotions)
            motion.PixelScale = _pixelScale;
        foreach (var entry in _owner.Items)
            entry.GraphiteMotion.PixelScale = _pixelScale;
    }

    private IEnumerable<DockGraphiteMotion> FixedMotions => [StartMotion, MusicMotion, DownloadsMotion, RecentsMotion, TrayMotion, KoyMotion];

    // ---- Hover etiketi ----

    [ObservableProperty]
    private string _labelText = "";

    [ObservableProperty]
    private UIElement? _labelTarget;

    [ObservableProperty]
    private bool _isLabelOpen;

    [ObservableProperty]
    private double _labelOpacity;

    [ObservableProperty]
    private double _labelRise = DockGraphite.LabelRiseDip;

    /// <summary>Etiketin simgeden uzaklığı (DIP): yüzende karonun, tam genişlikte şeridin dışına çıkar.</summary>
    public double LabelGap => _owner.IsFullWidthMode ? DockGraphite.LabelGapFullWidthDip : DockGraphite.LabelGapFloatingDip;

    public DockEdge Edge => _owner.Edge;

    /// <summary>
    /// Simgenin üstüne gelindi: yükselir, etiket 60 ms sonra belirir. Sürüklerken ve önizleme kutucuğu açıkken etiket çıkmaz.
    /// </summary>
    public void OnHover(DockGraphiteMotion motion, string? label, UIElement target)
    {
        if (!IsEnabled || _owner.IsReordering)
            return;

        if (_hovered is not null && !ReferenceEquals(_hovered, motion))
            _hovered.SetHover(false, !_owner.ReduceMotion);

        _hovered = motion;
        motion.SetHover(true, !_owner.ReduceMotion);

        if (!string.IsNullOrWhiteSpace(label) && !_owner.IsPreviewPopupOpen)
        {
            // Etiket zaten açıksa (komşu simgeden gelindi) açık kalır: yalnız metin ve yer değişir, solma baştan başlamaz.
            var switching = IsLabelOpen;
            _labelCloseIn = -1;
            LabelText = label;
            LabelTarget = target;
            if (!switching)
                _labelElapsed = _owner.ReduceMotion ? DockGraphite.LabelDelaySeconds + 1 : 0;
            ApplyLabel();
            IsLabelOpen = true;
        }
        else
        {
            CloseLabel();
        }

        _owner.RequestAnimation();
    }

    /// <summary>Simgeden ayrıldı: yerine iner, etiket kapanır.</summary>
    public void OnHoverEnd(DockGraphiteMotion motion)
    {
        if (!IsEnabled)
            return;

        motion.SetHover(false, !_owner.ReduceMotion);
        if (ReferenceEquals(_hovered, motion))
        {
            _hovered = null;
            // Hemen kapanmaz: kısa sürede komşu simgeye geçilirse aynı etiket kullanılır.
            if (IsLabelOpen)
                _labelCloseIn = DockGraphite.LabelSwitchGraceSeconds;
            else
                CloseLabel();
        }

        _owner.RequestAnimation();
    }

    /// <summary>Kapalı uygulamaya tıklandı: tek zıplama (hareket azaltmada yok).</summary>
    public void OnLaunch(DockGraphiteMotion motion, bool isRunning)
    {
        if (!IsEnabled || !DockGraphite.ShouldBounce(isRunning, _owner.ReduceMotion))
            return;

        motion.StartBounce();
        _owner.RequestAnimation();
    }

    private void CloseLabel()
    {
        _labelElapsed = -1;
        _labelCloseIn = -1;
        IsLabelOpen = false;
        LabelTarget = null;
    }

    private void ApplyLabel()
    {
        var (opacity, rise) = DockGraphite.Label(_labelElapsed);
        LabelOpacity = opacity;
        LabelRise = rise;
    }

    // ---- Adım ----

    /// <summary>Bütün Grafit hareketlerini ilerletir (DockViewModel.UpdateSprings çağırır). Hareket sürüyorsa true.</summary>
    public bool Step(double dt)
    {
        if (!IsEnabled)
            return false;

        var moving = false;
        foreach (var motion in FixedMotions)
            moving |= motion.IsMoving && motion.Step(dt);

        foreach (var entry in _owner.Items)
            moving |= entry.GraphiteMotion.IsMoving && entry.GraphiteMotion.Step(dt);

        if (_labelElapsed >= 0 && !DockGraphite.LabelSettled(_labelElapsed))
        {
            _labelElapsed += dt;
            ApplyLabel();
            moving = true;
        }

        if (_labelCloseIn >= 0)
        {
            _labelCloseIn -= dt;
            if (_labelCloseIn <= 0)
                CloseLabel();
            else
                moving = true;
        }

        return moving;
    }

    // ---- Öğe izleme: çalışma/etkinlik değişince gösterge ve hap yayla geçer ----

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) => SyncItems();

    private void SyncItems()
    {
        var current = _owner.Items.OfType<DockItemViewModel>().ToHashSet();
        foreach (var gone in _tracked.Where(t => !current.Contains(t)).ToList())
        {
            gone.PropertyChanged -= OnItemPropertyChanged;
            _tracked.Remove(gone);
        }

        var direction = DockGraphite.LiftDirection(_owner.Edge);
        foreach (var entry in _owner.Items)
        {
            entry.GraphiteMotion.PixelScale = _pixelScale;
            entry.GraphiteMotion.SetDirection(direction);
        }

        foreach (var item in current)
        {
            if (!_tracked.Add(item))
                continue;

            item.PropertyChanged += OnItemPropertyChanged;
            // Yeni gelen öğe hemen son hâlinde (açılışta bütün göstergeler büyümesin).
            item.GraphiteMotion.SetState(item.IsRunning, item.IsActive, animate: false);
        }
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not DockItemViewModel item || e.PropertyName is not (nameof(DockItemViewModel.IsRunning) or nameof(DockItemViewModel.IsActive)))
            return;

        item.GraphiteMotion.SetState(item.IsRunning, item.IsActive, animate: !_owner.ReduceMotion);
        _owner.RequestAnimation();
    }

    private void OnOwnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DockViewModel.IsFullWidthMode):
                OnPropertyChanged(nameof(ShowClassicCapsule));
                OnPropertyChanged(nameof(ShowClassicFullWidth));
                OnPropertyChanged(nameof(ShowIsland));
                OnPropertyChanged(nameof(ShowBar));
                OnPropertyChanged(nameof(LabelGap));
                OnPropertyChanged(nameof(TraySize));
                OnPropertyChanged(nameof(TrayCorner));
                OnPropertyChanged(nameof(TilePadding));
                UpdateGeometry();
                break;
            case nameof(DockViewModel.DockMargin):
            case nameof(DockViewModel.IsSnapped):
            case nameof(DockViewModel.DockHeight):
            case nameof(DockViewModel.CapsuleCornerRadius):
            case nameof(DockViewModel.ItemSize):
            case nameof(DockViewModel.IconSize):
                UpdateGeometry();
                break;
            case nameof(DockViewModel.NowPlayingCover):
                UpdateCover();
                break;
            case nameof(DockViewModel.ShowFullTray):
            case nameof(DockViewModel.ShowSmallTray):
                OnPropertyChanged(nameof(ShowTray));
                break;
            case nameof(DockViewModel.IsPreviewPopupOpen) when _owner.IsPreviewPopupOpen:
                CloseLabel();
                break;
        }
    }

    public void Dispose()
    {
        if (!IsEnabled)
            return;

        _owner.PropertyChanged -= OnOwnerPropertyChanged;
        _owner.Items.CollectionChanged -= OnItemsChanged;
        foreach (var item in _tracked)
            item.PropertyChanged -= OnItemPropertyChanged;
        _tracked.Clear();
    }
}
