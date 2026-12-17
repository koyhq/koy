using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Koy.Core.Lyrics;
using Koy.Core.Media;
using Koy.Core.Notch;
using Koy.Platform.Audio;

namespace Koy.App.Features.Music;

/// <summary>
/// Müzik paneli ViewModel'i. IMediaService ile arayüz arasındaki köprüyü kurar.
/// Zamanlayıcı yalnız panel Expanded durumundayken çalışır (%0 boşta CPU).
/// </summary>
public sealed partial class MusicViewModel : ObservableObject, IDisposable
{
    private readonly IMediaService _mediaService;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _progressTimer;
    private bool _isActive;
    private bool _disposed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLive))]
    private bool _hasTrack;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CollapsedLabel))]
    private string _title = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CollapsedLabel))]
    private string _artist = string.Empty;

    /// <summary>Kapalı çentikteki tek satır: "Şarkı · Sanatçı", sanatçı yoksa yalnız şarkı.</summary>
    public string CollapsedLabel => string.IsNullOrWhiteSpace(Artist) ? Title : Title + " · " + Artist;

    [ObservableProperty]
    private string _sourceAppId = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWavePlaying))]
    [NotifyPropertyChangedFor(nameof(IsButtonPlaying))]
    private bool _isPlaying;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWideCover))]
    private ImageSource? _thumbnail;

    /// <summary>
    /// Kapak yatay mı (video küçük resmi: Chrome/YouTube Windows'a ~150×83 verir). Yataysa kare alana kırpılıp
    /// iki katından fazla büyütülmez; tamamı gösterilir, arkasını aynı resmin bulanık hâli doldurur.
    /// </summary>
    public bool IsWideCover => Thumbnail is BitmapSource b && b.PixelHeight > 0 && b.PixelWidth > b.PixelHeight * 1.15;

    [ObservableProperty]
    private TimeSpan _position = TimeSpan.Zero;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLive))]
    private TimeSpan _duration = TimeSpan.Zero;

    /// <summary>
    /// Süresi olmayan oynatım (kick.com, Twitch, radyo yayını): ilerleme çubuğu ve "0:00 / 0:00" yerine CANLI rozeti
    /// gösterilir, ileri / geri soluk kalır.
    /// </summary>
    public bool IsLive => HasTrack && Duration <= TimeSpan.Zero;

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private string _positionText = "0:00";

    // Sürükleyerek sarma: karar mantığı Core'daki ScrubState'te; sürüklerken Progress / PositionText önizlemeyi gösterir,
    // oynatıcıdan gelen konum güncellemeleri onları değiştirmez (Position arkada akmaya devam eder).
    private readonly ScrubState _scrub = new();
    private readonly PlayheadClock _playhead = new();
    private readonly long _clockOrigin = Stopwatch.GetTimestamp();
    private TimeSpan ClockNow => Stopwatch.GetElapsedTime(_clockOrigin);

    // Yalnız açık kartın çizimi okur. Süre metni ve kapalı çentik için her karede bildirim üretmeyiz.
    public double SamplePlayhead() => _scrub.IsActive ? _scrub.Fraction : _playhead.FractionAt(ClockNow);

    partial void OnIsPlayingChanged(bool value)
    {
        _playhead.SetPlaying(value, ClockNow);
        if (_buttonState.Confirm(value))
            _pauseTimeout?.Stop();
    }

    [ObservableProperty]
    private bool _isScrubbing;

    /// <summary>Sürükleme balonundaki hedef süre.</summary>
    [ObservableProperty]
    private string _scrubText = string.Empty;

    [ObservableProperty]
    private string _durationText = "0:00";

    [ObservableProperty]
    private IReadOnlyList<MediaSessionInfo> _sessions = [];

    public bool HasMultipleSessions => Sessions.Count > 1;
    public bool ShowCollapsedMedia => HasTrack && IsPlaying;

    public event Action? TrackChanged;

    // Müzik kartındaki ve kapalı çentikteki ses çubukları: yakalama servisi yalnız biri görünür ve müzik çalarken alınır.
    // ~33 ms yakalamada 2 ms zamanlayıcı sapmasıyla 10 fps'e düşmesin diye 60 ms eşik: her 2 karede bir ≈15 fps.
    private const int CollapsedSpectrumIntervalMs = 60;
    private readonly Func<SpectrumCaptureService>? _spectrumAcquire;
    private readonly Action? _spectrumRelease;
    private SpectrumCaptureService? _spectrum;
    private bool _spectrumAllowed;
    private bool _isCollapsedViewing;

    /// <summary>Çubukların düzeyleri (arayüz iş parçacığında güncellenir).</summary>
    public SpectrumFeed Spectrum { get; }

    /// <summary>Kartta çubuk satırı gösterilsin mi (ayar açık, pil tasarrufu hareketi kısmıyor, yakalama mümkün).</summary>
    [ObservableProperty]
    private bool _showSpectrum;

    // Aynı kapağın paletini açık kart ve kapalı çentik paylaşır.
    private MusicCardStyle _cardStyle = MusicCardStyle.Tinted;
    private readonly bool _useCollapsedPalette;
    private CoverFingerprint? _coverKey;
    private int _paletteGeneration;

    /// <summary>Kart kapaktan boyanıyor (stil Düz değil ve kapak renkli). Değilse XAML Tokens fırçalarında kalır.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardOpaque))]
    private bool _hasTint;

    /// <summary>Kartın zemini küçültülmüş kapak (Albüm kapağı stili, renkli kapak).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardOpaque))]
    private bool _hasBackdrop;

    /// <summary>Kart zemini opak: altındaki çentik arka planı görünmez (canlı arka plan çözülmez, <see cref="MusicCardCoverage"/>).</summary>
    public bool IsCardOpaque => MusicCardCoverage.IsOpaque(HasTint, HasBackdrop, _cardAlpha);

    [ObservableProperty]
    private Brush? _cardBrush;

    /// <summary>Kapalı çentik "Albüm rengi" kipi için tam opak albüm rengi fırçası (müzik kartı Düz kalsa bile üretilir).</summary>
    [ObservableProperty]
    private Brush? _collapsedAlbumBrush;

    [ObservableProperty]
    private Brush? _subTextBrush;

    [ObservableProperty]
    private Brush? _spectrumBrush;

    /// <summary>Açık kartın dalga, süre ve düğme rengi. Kapalı çentiğin renk ayarından bağımsız.</summary>
    [ObservableProperty]
    private SolidColorBrush? _trackAccent;

    /// <summary>Müzik sayfasında akan zeminin üç leke rengi (#182); kapak paleti yoksa null.</summary>
    [ObservableProperty]
    private Koy.Core.Appearance.Rgb[]? _blobColors;

    [ObservableProperty]
    private NotchVisualizerStyle _visualizerStyle = NotchVisualizerStyle.Bars;

    [ObservableProperty]
    private NotchVisualizerColorSource _visualizerColorSource = NotchVisualizerColorSource.Accent;

    [ObservableProperty]
    private int _visualizerBarCount = 5;

    /// <summary>Kapak arka planının altındaki hafif ton (Card, alfa 0,30).</summary>
    [ObservableProperty]
    private Brush? _tintOverlayBrush;

    /// <summary>32 px kapak; kart büyütür (UniformToFill, Linear). Dondurulmuş.</summary>
    [ObservableProperty]
    private Brush? _backdropBrush;

    /// <summary>
    /// Yatay (video) kapağın arkasındaki bulanık zemin: ~24 px kapağın büyütülmüşü, kart stilinden bağımsız. BlurEffect
    /// yerine kullanılır; shader efekti yazılımla çizimde de Direct3D yığınını (~140 MB, geri verilmez) yüklüyordu.
    /// </summary>
    [ObservableProperty]
    private Brush? _coverBlurBrush;

    /// <summary>Müzik kartı stili; çentik kurulurken ayardan verilir.</summary>
    public void SetCardStyle(MusicCardStyle style)
    {
        if (style == _cardStyle)
            return;

        _cardStyle = style;
        _coverKey = null;
        UpdateCoverPalette(_mediaService.Current?.Thumbnail);
    }

    private void UpdateCoverPalette(byte[]? bytes)
    {
        // Açık kartın dalgası Düz stilde de kapağı izler. Aynı kapak için tekrar örnekleme yapılmaz.
        if (bytes is null || bytes.Length == 0)
        {
            _paletteGeneration++;
            _coverKey = null;
            ApplyPalette(null, null);
            return;
        }

        var key = CoverFingerprint.Of(bytes);
        if (key == _coverKey)
            return; // aynı kapak: yeniden hesaplanmaz

        _coverKey = key;
        var generation = ++_paletteGeneration;
        var wantBackdrop = _cardStyle == MusicCardStyle.Artwork;
        // 32 px çözüm ve palet arka planda; sonuç arayüz iş parçacığında uygulanır (parça artık değiştiyse atılır).
        Task.Run(() => CoverSampler.Sample(bytes, wantBackdrop)).ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully)
                _dispatcher.InvokeAsync(() =>
                {
                    if (!_disposed && generation == _paletteGeneration)
                        ApplyPalette(t.Result.Palette, t.Result.Small);
                });
        }, TaskScheduler.Default);
    }

    // Albüm rengi stilinde kart zemini çentiğin etkin malzemesinin opaklığında (onaylı demo CamMuzikKarti.dc.html):
    // Katı 255, Buzlu 219, Cam 184. Kapak resmi stili opak kalır; okunurluğu koyu perde sağlar.
    private byte _cardAlpha = 255;
    private CoverPalette? _palette;

    /// <summary>Albüm rengi kart zemininin alfası; çentik malzemesi değişince çentik verir.</summary>
    public void SetCardAlpha(byte alpha)
    {
        if (alpha == _cardAlpha)
            return;

        _cardAlpha = alpha;
        OnPropertyChanged(nameof(IsCardOpaque));
        if (_palette is not null && _cardStyle != MusicCardStyle.Neutral)
            CardBrush = CardFill(_palette, _cardAlpha);
    }

    private static ImageBrush FrozenImageBrush(BitmapSource image)
    {
        var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// 0.3 Grafit: kapak renginin müzik karosuna durgun radyal sızıntısı (kapağın olduğu soldan). Kart stilinden
    /// bağımsız; paletsiz kapakta null. Bir kez kurulur, dondurulur; animasyon ve zamanlayıcı yok.
    /// </summary>
    [ObservableProperty]
    private Brush? _coverLeakBrush;

    private static RadialGradientBrush LeakFill(CoverPalette palette)
    {
        var colors = CoverBlobs.ColorsFrom(palette);
        var center = new Point(0.18, 0.5);
        var brush = new RadialGradientBrush { Center = center, GradientOrigin = center, RadiusX = 0.6, RadiusY = 1.0 };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x29, colors[0].R, colors[0].G, colors[0].B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x12, colors[2].R, colors[2].G, colors[2].B), 0.5));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, colors[2].R, colors[2].G, colors[2].B), 0.8));
        brush.Freeze();
        return brush;
    }

    private void ApplyPalette(CoverPalette? palette, BitmapSource? small)
    {
        _palette = palette;
        CoverLeakBrush = palette is null || _cardStyle == MusicCardStyle.Neutral ? null : LeakFill(palette);
        if (palette is null)
        {
            CollapsedAlbumBrush = null;
            HasTint = false;
            HasBackdrop = false;
            CardBrush = SubTextBrush = SpectrumBrush = TintOverlayBrush = BackdropBrush = null;
            TrackAccent = null;
            BlobColors = null;
            return;
        }

        // Düz kartta yalnız dalga için çıkarılan palet kapalı çentiğin zeminini değiştirmesin.
        var needsCollapsedBrush = _useCollapsedPalette || _cardStyle != MusicCardStyle.Neutral ||
            VisualizerColorSource == NotchVisualizerColorSource.Artwork;
        CollapsedAlbumBrush = needsCollapsedBrush ? CardFill(palette, 255) : null;
        TrackAccent = Solid(palette.Spectrum, 255);
        BlobColors = CoverBlobs.ColorsFrom(palette);
        SpectrumBrush = VisualizerColorSource == NotchVisualizerColorSource.Artwork
            ? Solid(palette.Spectrum, 0xBF)
            : null;

        if (_cardStyle == MusicCardStyle.Neutral)
        {
            HasTint = false;
            HasBackdrop = false;
            CardBrush = SubTextBrush = TintOverlayBrush = BackdropBrush = null;
            return;
        }

        // Çok renkli kapak çoğunlukla uygulama simgesidir (kapaksız yayın): büyütülmüş simge zemini yerine renk karışımı.
        if (palette.Blend is not null)
            small = null;

        CardBrush = CardFill(palette, _cardAlpha);
        SubTextBrush = Solid(palette.SubText, 255);
        if (small is not null)
        {
            TintOverlayBrush = Solid(palette.Card, 0x4D); // alfa 0,30
            BackdropBrush = FrozenImageBrush(small);
        }
        else
        {
            TintOverlayBrush = BackdropBrush = null;
        }

        HasBackdrop = small is not null;
        HasTint = true;
    }

    // Çok renkli kapakta (Chrome logosu gibi) kart tek tona boyanmaz: nötr zemin üstünde her renk bir köşeden yumuşakça
    // yayılır (D tasarımı, "renk karışımı"). Fırça bir kez kurulur ve dondurulur; animasyon yok.
    private static readonly Point[] BlendSpots = [new(0.12, 0.18), new(0.88, 0.12), new(0.18, 0.92), new(0.86, 0.88)];

    private static Brush CardFill(CoverPalette palette, byte alpha)
    {
        if (palette.Blend is not { Count: > 0 } colors)
            return Solid(palette.Card, alpha);

        var area = new RectangleGeometry(new Rect(0, 0, 1, 1));
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Solid(palette.Card, alpha), null, area));
        for (var i = 0; i < colors.Count && i < BlendSpots.Length; i++)
        {
            var c = colors[i];
            var glow = new RadialGradientBrush(Color.FromArgb((byte)(0x59 * alpha / 255), c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B))
            {
                Center = BlendSpots[i],
                GradientOrigin = BlendSpots[i],
                RadiusX = 0.7,
                RadiusY = 0.8,
            };
            glow.Freeze();
            group.Children.Add(new GeometryDrawing(glow, null, area));
        }

        var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush Solid(Koy.Core.Appearance.Rgb c, byte alpha)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        brush.Freeze();
        return brush;
    }

    /// <summary>Müzik kartındaki eşzamanlı sözler.</summary>
    public LyricsViewModel Lyrics { get; }

    /// <summary>Müzik sayfasında kapak yerine dönen plak (#182).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCoverMode))]
    private bool _isVinyl;

    public bool IsCoverMode => !IsVinyl;

    /// <summary>Kullanıcı plak düğmesine bastı; ayar kalıcı olarak kaydedilmeli.</summary>
    public event Action<bool>? VinylToggled;

    /// <summary>Ayardaki plak modu (her çentik açılışında ve ayar değişince).</summary>
    public void SetVinyl(bool vinyl) => IsVinyl = vinyl;

    [RelayCommand]
    private void ToggleVinyl()
    {
        IsVinyl = !IsVinyl;
        VinylToggled?.Invoke(IsVinyl);
    }

    public MusicViewModel(IMediaService mediaService, Dispatcher? dispatcher = null,
        Func<SpectrumCaptureService>? spectrumAcquire = null, Action? spectrumRelease = null,
        ILyricsProvider? lyricsProvider = null, MusicCardStyle cardStyle = MusicCardStyle.Tinted,
        NotchVisualizerStyle visualizerStyle = NotchVisualizerStyle.Bars,
        NotchVisualizerColorSource visualizerColorSource = NotchVisualizerColorSource.Accent,
        int visualizerBarCount = 5,
        bool extractCoverPalette = false)
    {
        _mediaService = mediaService;
        _cardStyle = cardStyle;
        _useCollapsedPalette = extractCoverPalette;
        _visualizerStyle = visualizerStyle;
        _visualizerColorSource = visualizerColorSource;
        _visualizerBarCount = NotchVisualizer.ClampBarCount(visualizerBarCount);
        _dispatcher = dispatcher ?? System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        _spectrumAcquire = spectrumAcquire;
        _spectrumRelease = spectrumRelease;
        Spectrum = new SpectrumFeed(SpectrumCaptureService.BandCount, _dispatcher);
        Lyrics = new LyricsViewModel(mediaService, lyricsProvider, _dispatcher);
        Lyrics.PropertyChanged += OnLyricsPropertyChanged;

        _progressTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _progressTimer.Tick += OnProgressTick;

        _mediaService.Changed += OnMediaChanged;
        _mediaService.TimelineChanged += OnTimelineChanged;
        _mediaService.SessionsChanged += OnSessionsChanged;

        if (_mediaService.Current is not null)
            ApplyMediaInfo(_mediaService.Current);

        if (_mediaService.Timeline is not null)
            ApplyTimeline(_mediaService.Timeline);

        Sessions = _mediaService.Sessions;
    }

    public void SetActive(bool active)
    {
        _isActive = active;
        Lyrics.SetPanelActive(active);
        UpdateProgressTimer();
    }

    /// <summary>Kapalı çentikte çalan müzik çubukları görünüyor mu (yalnız çentik görünür ve Collapsed iken).</summary>
    public void SetCollapsedSpectrumActive(bool active)
    {
        if (_isCollapsedViewing == active)
            return;

        _isCollapsedViewing = active;
        // Kapalı çentikteki ilerleme halkası da saniyede bir ilerler; görünmüyorsa zamanlayıcı durur (AGENTS #5).
        UpdateProgressTimer();
    }

    // Sözler çubukların yerini alır: açık kartta görünmeyen çubuk için ses yakalanmaz (AGENTS #5).
    private void OnLyricsPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LyricsViewModel.IsShown))
            UpdateSpectrum();
    }

    /// <summary>Ses çubukları izinli mi (Çentik ayarındaki "kapak ve dalga" açık ve pil tasarrufu hareketi kısmıyor).</summary>
    public void SetSpectrumAllowed(bool allowed)
    {
        _spectrumAllowed = allowed;
        ShowSpectrum = allowed && _spectrumAcquire is not null;
        UpdateSpectrum();
    }

    // Yakalama yalnız açık müzik kartı ya da görünür kapalı çentik varken ve müzik çalarken sürer; aksi halde %0 CPU.
    private void UpdateSpectrum()
    {
        var wantExpanded = _isActive && !Lyrics.IsShown;
        var wantCollapsed = _isCollapsedViewing;
        var want = !_disposed && HasTrack && IsPlaying && ShowSpectrum && (wantExpanded || wantCollapsed);
        Spectrum.SetMinIntervalMs(wantExpanded ? 0 : CollapsedSpectrumIntervalMs);
        if (want && _spectrum is null)
        {
            try
            {
                _spectrum = _spectrumAcquire!();
                _spectrum.LevelsUpdated += Spectrum.Push;
            }
            catch (Exception ex)
            {
                Koy.Core.Diagnostics.CrashLog.Write("Müzik çubukları başlatılamadı", ex);
                _spectrum = null;
            }
        }
        else if (!want && _spectrum is not null)
        {
            _spectrum.LevelsUpdated -= Spectrum.Push;
            _spectrum = null;
            _spectrumRelease?.Invoke();
            Spectrum.Clear();
        }
    }

    private void UpdateProgressTimer()
    {
        UpdateSpectrum();
        if ((_isActive || _isCollapsedViewing) && HasTrack && IsPlaying)
        {
            if (!_progressTimer.IsEnabled)
                _progressTimer.Start();
        }
        else
        {
            if (_progressTimer.IsEnabled)
                _progressTimer.Stop();
        }
    }

    [RelayCommand]
    private async Task Next() => await _mediaService.NextAsync();

    [RelayCommand]
    private async Task Previous() => await _mediaService.PreviousAsync();

    [RelayCommand]
    private async Task Seek(double progressFraction)
    {
        if (Duration > TimeSpan.Zero)
        {
            var clamped = Math.Clamp(progressFraction, 0.0, 1.0);
            var target = TimeSpan.FromTicks((long)(Duration.Ticks * clamped));
            ReleaseWavePause();
            Position = target;
            _playhead.Synchronize(target, Duration, IsPlaying, ClockNow, jump: true);
            Progress = clamped;
            PositionText = FormatTime(target);
            await _mediaService.SeekAsync(target);
        }
    }

    /// <summary>Sürükleme başlar; süresi bilinmiyorsa (canlı) false döner.</summary>
    public bool BeginScrub(double fraction)
    {
        if (!_scrub.Begin(Duration, fraction))
            return false;

        IsScrubbing = true;
        ShowScrubPreview();
        return true;
    }

    public void MoveScrub(double fraction)
    {
        if (!_scrub.IsActive)
            return;

        _scrub.Move(fraction);
        ShowScrubPreview();
    }

    /// <summary>Bırakma: tek bir seek gönderilir.</summary>
    public async Task EndScrub()
    {
        if (_scrub.End() is not { } target)
            return;

        IsScrubbing = false;
        ScrubText = string.Empty;
        ReleaseWavePause();
        Position = target;
        _playhead.Synchronize(target, Duration, IsPlaying, ClockNow, jump: true);
        Progress = ScrubState.FractionOf(target, Duration);
        PositionText = FormatTime(target);
        await _mediaService.SeekAsync(target);
    }

    /// <summary>Esc / yakalama kaybı: eski konuma dönülür, seek gönderilmez.</summary>
    public void CancelScrub()
    {
        if (!_scrub.IsActive)
            return;

        _scrub.Cancel();
        IsScrubbing = false;
        ScrubText = string.Empty;
        Progress = ScrubState.FractionOf(Position, Duration);
        PositionText = FormatTime(Position);
    }

    /// <summary>Klavye: sol / sağ ok ±5 sn sarar.</summary>
    public async Task StepSeek(int direction)
    {
        if (_scrub.IsActive || ScrubState.StepTarget(Position, Duration, ScrubState.KeyStep * direction) is not { } target)
            return;

        await Seek(ScrubState.FractionOf(target, Duration));
    }

    private void ShowScrubPreview()
    {
        Progress = _scrub.Fraction;
        ScrubText = _scrub.Text;
        PositionText = _scrub.Text;
    }

    [RelayCommand]
    private async Task SelectSession(string sessionId) => await _mediaService.SelectSessionAsync(sessionId);

    private void OnMediaChanged(object? sender, MediaInfo? info)
    {
        _dispatcher.InvokeAsync(() =>
        {
            var oldTitle = Title;
            if (info is null || info.Title != Title || info.Artist != Artist || MediaAppName.FromSourceAppId(info.SourceAppId) != SourceAppId)
            {
                ResetButtonFeedback();
                ReleaseWavePause();
                CancelScrub();
                // Kapak yüklenirken yeni zaman çizelgesi başlıktan önce gelmiş olabilir.
                var timeline = info is null ? null : _mediaService.Timeline;
                _playhead.Synchronize(
                    timeline is null ? TimeSpan.Zero : PlaybackClock.PositionAt(timeline, info!.IsPlaying, DateTimeOffset.Now),
                    timeline is null ? TimeSpan.Zero : PlaybackClock.Duration(timeline),
                    info?.IsPlaying == true, ClockNow, jump: true);
            }
            ApplyMediaInfo(info);
            if (HasTrack && oldTitle != Title)
                TrackChanged?.Invoke();
        });
    }

    private void OnTimelineChanged(object? sender, PlaybackTimeline? timeline)
    {
        _dispatcher.InvokeAsync(() => ApplyTimeline(timeline));
    }

    private void OnSessionsChanged(object? sender, IReadOnlyList<MediaSessionInfo> sessions)
    {
        _dispatcher.InvokeAsync(() =>
        {
            Sessions = sessions;
            OnPropertyChanged(nameof(HasMultipleSessions));
        });
    }

    private void ApplyMediaInfo(MediaInfo? info)
    {
        if (info is null || string.IsNullOrWhiteSpace(info.Title))
        {
            HasTrack = false;
            Title = string.Empty;
            Artist = string.Empty;
            SourceAppId = string.Empty;
            IsPlaying = false;
            Thumbnail = null;
            _coverTracker.Reset();
            UpdateCoverPalette(null);
            UpdateProgressTimer();
            OnPropertyChanged(nameof(ShowCollapsedMedia));
            return;
        }

        HasTrack = true;
        Title = info.Title;
        Artist = info.Artist;
        SourceAppId = MediaAppName.FromSourceAppId(info.SourceAppId);
        IsPlaying = info.IsPlaying;
        // Oynat/duraklat ve aynı albümün parçaları aynı kapağı getirir: yeniden çözülmez, fırça ve geçiş tetiklenmez.
        if (_coverTracker.HasChanged(info.Thumbnail))
        {
            Thumbnail = DecodeThumbnail(info.Thumbnail);
            if (Thumbnail is null)
                _coverTracker.Reset();
        }

        UpdateCoverPalette(info.Thumbnail);

        UpdateProgressTimer();
        OnPropertyChanged(nameof(ShowCollapsedMedia));
    }

    private void ApplyTimeline(PlaybackTimeline? timeline)
    {
        if (timeline is null)
        {
            ReleaseWavePause();
            CancelScrub();
            Position = TimeSpan.Zero;
            Duration = TimeSpan.Zero;
            _playhead.Synchronize(Position, Duration, false, ClockNow);
            Progress = 0;
            PositionText = "0:00";
            DurationText = "0:00";
            return;
        }

        var duration = PlaybackClock.Duration(timeline);
        if (duration != Duration)
            ReleaseWavePause();
        Duration = duration;
        Position = PlaybackClock.PositionAt(timeline, IsPlaying, DateTimeOffset.Now);
        _playhead.Synchronize(Position, Duration, IsPlaying, ClockNow);
        DurationText = FormatTime(Duration);
        if (_scrub.IsActive)
        {
            // Parça değiştiyse sürükleme geçersiz; yoksa önizleme kazanır.
            if (Duration <= TimeSpan.Zero)
                CancelScrub();
            else
                return;
        }

        Progress = Duration.TotalSeconds > 0 ? Math.Clamp(Position.TotalSeconds / Duration.TotalSeconds, 0.0, 1.0) : 0.0;
        PositionText = FormatTime(Position);
        DurationText = FormatTime(Duration);
    }

    private void OnProgressTick(object? sender, EventArgs e)
    {
        if (!IsPlaying || Duration <= TimeSpan.Zero)
            return;

        var nextPos = Position + TimeSpan.FromSeconds(1);
        if (nextPos > Duration)
            nextPos = Duration;

        Position = nextPos;
        if (_scrub.IsActive)
            return;

        Progress = Math.Clamp(Position.TotalSeconds / Duration.TotalSeconds, 0.0, 1.0);
        PositionText = FormatTime(Position);
    }

    private static string FormatTime(TimeSpan time) => ScrubState.FormatTime(time);

    // Yatay kapakta arkadaki bulanık zemin: kapağın ~24 px'e küçültülmüş hâli, ekranda yumuşak büyütülür (sahte blur).
    partial void OnThumbnailChanged(ImageSource? value)
    {
        if (!IsWideCover || value is not BitmapSource cover)
        {
            CoverBlurBrush = null;
            return;
        }

        var scale = 24.0 / cover.PixelWidth;
        var small = new TransformedBitmap(cover, new ScaleTransform(scale, scale));
        small.Freeze();
        CoverBlurBrush = FrozenImageBrush(small);
    }

    private static BitmapImage? DecodeThumbnail(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0)
            return null;

        try
        {
            // Büyük müzik kartında kapak 172 DIP; %150 ölçekte ~260 piksel gerekir. Kaynak daha büyükse
            // MaxCoverPixels'e indirilir (bellek ~400 KB), küçükse olduğu gibi çözülür: büyütmek netlik katmaz,
            // ölçeklemeyi ekranda yüksek kaliteli süzgeç yapar.
            var width = ReadPixelWidth(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            if (width > MaxCoverPixels)
                bitmap.DecodePixelWidth = MaxCoverPixels;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = new MemoryStream(bytes);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private const int MaxCoverPixels = 320;

    private readonly CoverChangeTracker _coverTracker = new();

    // Yalnız başlık okunur (OnDemand + DelayCreation): piksel çözülmez.
    private static int ReadPixelWidth(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            return decoder.Frames.Count > 0 ? decoder.Frames[0].PixelWidth : 0;
        }
        catch
        {
            return 0;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _paletteGeneration++;
        Lyrics.PropertyChanged -= OnLyricsPropertyChanged;
        Lyrics.Dispose();
        UpdateSpectrum();
        _progressTimer.Stop();
        _pauseTimeout?.Stop();
        _progressTimer.Tick -= OnProgressTick;
        _mediaService.Changed -= OnMediaChanged;
        _mediaService.TimelineChanged -= OnTimelineChanged;
        _mediaService.SessionsChanged -= OnSessionsChanged;
    }
}
