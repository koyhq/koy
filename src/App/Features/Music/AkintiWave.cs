using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Koy.App.Resources;
using Koy.Core.Animation;
using Koy.Core.Media;

namespace Koy.App.Features.Music;

/// <summary>Açık müzik kartında ses ve sarma aynı çizimdedir. Ses zarfı belirler, akış ekranın saatini izler.</summary>
public sealed class AkintiWave : FrameworkElement
{
    private const FrameworkPropertyMetadataOptions Render = FrameworkPropertyMetadataOptions.AffectsRender;
    public static readonly DependencyProperty PlayerProperty = DependencyProperty.Register(
        nameof(Player), typeof(MusicViewModel), typeof(AkintiWave), new FrameworkPropertyMetadata(null, Render, OnSourceChanged));
    public static readonly DependencyProperty FeedProperty = DependencyProperty.Register(
        nameof(Feed), typeof(SpectrumFeed), typeof(AkintiWave), new FrameworkPropertyMetadata(null, Render, OnSourceChanged));
    public static readonly DependencyProperty IsPlayingProperty = DependencyProperty.Register(
        nameof(IsPlaying), typeof(bool), typeof(AkintiWave), new FrameworkPropertyMetadata(false, Render, OnSourceChanged));
    public static readonly DependencyProperty ShowSpectrumProperty = DependencyProperty.Register(
        nameof(ShowSpectrum), typeof(bool), typeof(AkintiWave), new FrameworkPropertyMetadata(true, Render, OnSourceChanged));
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(AkintiWave), new FrameworkPropertyMetadata(0.0, Render, OnSourceChanged));
    public static readonly DependencyProperty ShowPlayheadProperty = DependencyProperty.Register(
        nameof(ShowPlayhead), typeof(bool), typeof(AkintiWave), new FrameworkPropertyMetadata(true, Render, OnSourceChanged));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(SolidColorBrush), typeof(AkintiWave), new FrameworkPropertyMetadata(Brushes.White, Render));

    public MusicViewModel? Player { get => (MusicViewModel?)GetValue(PlayerProperty); set => SetValue(PlayerProperty, value); }
    public SpectrumFeed? Feed { get => (SpectrumFeed?)GetValue(FeedProperty); set => SetValue(FeedProperty, value); }
    public bool IsPlaying { get => (bool)GetValue(IsPlayingProperty); set => SetValue(IsPlayingProperty, value); }
    public bool ShowSpectrum { get => (bool)GetValue(ShowSpectrumProperty); set => SetValue(ShowSpectrumProperty, value); }
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public bool ShowPlayhead { get => (bool)GetValue(ShowPlayheadProperty); set => SetValue(ShowPlayheadProperty, value); }
    public SolidColorBrush Fill { get => (SolidColorBrush)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    private readonly AkintiSignal _signal = new();
    private readonly AkintiTrace[] _traces = [new(2.6, 1), new(1.65, 0.62), new(1.4, 0.36)];
    private SpectrumFeed? _source;
    private readonly FramePacer _pacer = new();
    private bool _rendering;
    private long _lastSound;
    private double _targetEnergy;
    private double _quietSeconds;
    private Size _shapeSize;

    public AkintiWave()
    {
        Loaded += (_, _) => UpdateSource();
        IsVisibleChanged += (_, _) => UpdateSource();
        Unloaded += (_, _) => SetSource(null, false);
    }

    private static void OnSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((AkintiWave)d).UpdateSource();

    private bool FollowPosition => ShowPlayhead && Player is not null;

    private void UpdateSource()
    {
        var active = IsLoaded && IsVisible && IsPlaying;
        SetSource(active && ShowSpectrum ? Feed : null, active);
    }

    private void SetSource(SpectrumFeed? source, bool active)
    {
        if (_source != source)
        {
            if (_source is not null)
                _source.Updated -= OnLevels;
            _source = source;
            _lastSound = 0;
            if (_source is not null)
                _source.Updated += OnLevels;
        }
        SetRendering(active && Motion.Enabled && (FollowPosition || _lastSound != 0));
    }

    private void OnLevels()
    {
        // Aynı ses paketini birkaç karede kullanırken bantları yalnız bir kez tara.
        _targetEnergy = _source is not null && Motion.Enabled ? AkintiSignal.LevelEnergy(_source.Levels) : 0;
        _lastSound = _targetEnergy > 0 ? Stopwatch.GetTimestamp() : 0;
        UpdateSource();
    }

    private void SetRendering(bool enabled)
    {
        if (_rendering == enabled)
            return;
        _rendering = enabled;
        _pacer.Reset();
        _quietSeconds = 0;
        if (enabled)
            CompositionTarget.Rendering += OnRendering;
        else
            CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!_rendering || !Motion.Enabled)
        {
            SetRendering(false);
            return;
        }
        if (_pacer.Tick(((RenderingEventArgs)e).RenderingTime) is not { } dt)
            return;

        // Yakalama sessizlik karesi göndermeden de durabilir.
        if (_lastSound != 0 && Stopwatch.GetElapsedTime(_lastSound).TotalMilliseconds > 350)
            _lastSound = 0;

        if (_lastSound != 0 && _signal.AdvanceEnergy(_targetEnergy, dt / Motion.Scale))
        {
            _quietSeconds = 0;
            _shapeSize = default;
            InvalidateVisual();
        }
        else if (!FollowPosition)
        {
            SetRendering(false);
        }
        else
        {
            // Sessizlikte geometri sabit. Yalnız ilerleyen zaman için en çok 30 Hz çiz.
            _quietSeconds += dt;
            if (_quietSeconds >= 1.0 / 30)
            {
                _quietSeconds %= 1.0 / 30;
                InvalidateVisual();
            }
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (RenderSize.Width <= 0 || RenderSize.Height <= 0)
            return;

        var progress = ShowPlayhead && Player is { } player ? player.SamplePlayhead() : Progress;
        var fraction = double.IsFinite(progress) ? Math.Clamp(progress, 0, 1) : 0;
        var played = (Fill ?? Brushes.White).Color;
        var remaining = Color.FromArgb((byte)(played.A * 0.38), played.R, played.G, played.B);
        // Sararken veya ses yokken yalnız renk sınırı ile imleç değişir, eğriler yeniden hesaplanmaz.
        for (var i = _traces.Length - 1; i >= 0; i--)
        {
            if (_shapeSize != RenderSize)
                _traces[i].UpdateShape(_signal, i, RenderSize);
            _traces[i].Draw(drawingContext, played, remaining, fraction);
        }
        _shapeSize = RenderSize;

        if (!ShowPlayhead)
            return;
        var dot = _signal.DotAt(fraction, RenderSize.Width, RenderSize.Height);
        drawingContext.DrawEllipse(Brushes.White, null, new Point(dot.X, dot.Y), dot.Radius, dot.Radius);
    }
}
