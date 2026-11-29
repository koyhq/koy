using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Koy.App.Resources;
using Koy.Core.Animation;
using Koy.Core.Appearance;

namespace Koy.App.Features.Settings.Graphite;

/// <summary>
/// Koy penceresindeki Grafit yaylarının tek kare döngüsü: <c>CompositionTarget.Rendering</c> yalnız en az bir yay
/// hareket ederken bağlıdır, sonuncusu durunca çözülür (AGENTS #6); en çok 60 kare/sn. Hareket kapalıysa (hız Kapalı,
/// "animasyonları azalt", pil tasarrufu) değer anında atanır, döngü hiç kurulmaz.
/// </summary>
public static class KoyGraphiteMotion
{
    private static readonly List<GraphiteSpring> Active = [];
    private static readonly Stopwatch Clock = new();
    private static bool _subscribed;
    private static double _last;
    private static double _lastFrame;

    /// <summary>Ölçüm için: döngü bağlı mı ve şimdiye kadar çizilen kare sayısı.</summary>
    public static bool IsRunning => _subscribed;
    public static long Frames { get; private set; }

    /// <summary>Hareket kapalı mı (Koy penceresinin hız çarpanı 0).</summary>
    public static bool Instant => !Motion.Enabled;

    internal static void Start(GraphiteSpring spring)
    {
        if (!Active.Contains(spring))
            Active.Add(spring);
        if (_subscribed)
            return;

        _subscribed = true;
        Clock.Restart();
        _last = 0;
        _lastFrame = -1;
        CompositionTarget.Rendering += OnRendering;
    }

    internal static void Stop(GraphiteSpring spring)
    {
        Active.Remove(spring);
        if (Active.Count == 0)
            Unsubscribe();
    }

    private static void Unsubscribe()
    {
        if (!_subscribed)
            return;
        _subscribed = false;
        CompositionTarget.Rendering -= OnRendering;
        Clock.Stop();
    }

    private static void OnRendering(object? sender, EventArgs e)
    {
        var now = Clock.Elapsed.TotalSeconds;
        // 60 fps sınırı: yüksek yenilemeli ekranda her kare çizilmez (yazılımla çizimde maliyet kare sayısıyla orantılı).
        if (_lastFrame >= 0 && now - _lastFrame < KoyWindowGraphite.MinFrameInterval)
            return;
        _lastFrame = now;

        var dt = Math.Min(now - _last, 0.05);
        _last = now;
        Frames++;

        for (var i = Active.Count - 1; i >= 0; i--)
        {
            var spring = Active[i];
            if (!spring.Advance(dt))
                Active.RemoveAt(i);
        }

        if (Active.Count == 0)
            Unsubscribe();
    }
}

/// <summary>
/// Tek bir kritik sönümlü yay ve onu öğeye yazan geri çağrı. Hedef değişince döngüye katılır, durunca ayrılır; yarıda yön
/// değişince hız korunur (geri sekme yok).
/// </summary>
public sealed class GraphiteSpring
{
    private readonly Action<double> _apply;
    private readonly Action? _settled;
    private Spring _spring;

    /// <param name="restThreshold">Durma eşiği (değerin biriminde).</param>
    /// <param name="distance">Tipik yol (değerin biriminde); süre eşik/yol oranından hesaplanır. Birim ilerlemede 1.</param>
    public GraphiteSpring(double initial, double seconds, Action<double> apply, Action? settled = null,
        double restThreshold = KoyWindowGraphite.UnitRestThreshold, double distance = 1)
    {
        _apply = apply;
        _settled = settled;
        RestThreshold = restThreshold;
        Distance = distance;
        _spring = Make(initial, seconds);
    }

    private double RestThreshold { get; }
    private double Distance { get; }

    public double Value => _spring.Value;
    public double Target => _spring.Target;
    public bool IsMoving { get; private set; }

    /// <summary>Hedefe <paramref name="seconds"/> sürede (kritik sönümlü) gider; hareket kapalıysa anında.</summary>
    public void AnimateTo(double target, double seconds)
    {
        if (KoyGraphiteMotion.Instant)
        {
            SnapTo(target);
            return;
        }

        if (target == _spring.Target && !IsMoving && _spring.Value == target)
            return;

        // Süre (sertlik) değişirse yayı aynı konum ve hızla yeniden kur: açılış ve kapanış farklı sürer.
        var value = _spring.Value;
        var velocity = _spring.Velocity;
        _spring = Make(value, seconds);
        _spring.Kick(velocity);
        _spring.Target = target;
        IsMoving = true;
        KoyGraphiteMotion.Start(this);
    }

    public void SnapTo(double value)
    {
        KoyGraphiteMotion.Stop(this);
        IsMoving = false;
        _spring.SnapTo(value);
        _apply(value);
        _settled?.Invoke();
    }

    internal bool Advance(double dt)
    {
        var moving = _spring.Step(dt);
        _apply(_spring.Value);
        if (moving)
            return true;

        IsMoving = false;
        _settled?.Invoke();
        return false;
    }

    private Spring Make(double initial, double seconds)
    {
        var k = KoyWindowGraphite.StiffnessFor(seconds, Math.Clamp(RestThreshold / Distance, 1e-4, 0.5));
        var spring = new Spring(initial)
        {
            Stiffness = k,
            RestThreshold = RestThreshold,
            VelocityThreshold = KoyWindowGraphite.VelocityThresholdFor(k, RestThreshold),
        };
        spring.Damping = spring.CriticalDamping;
        return spring;
    }
}

/// <summary>Anahtar düğmesinin Grafit yayı (210 ms, geri sekmesiz + ScaleX sıkışma); <see cref="Motion.KnobOn"/> Grafit penceresinde buraya gelir.</summary>
public static class KoyGraphiteKnob
{
    private static readonly DependencyProperty StateProperty =
        DependencyProperty.RegisterAttached("KnobState", typeof(KnobState), typeof(KoyGraphiteKnob));

    private sealed class KnobState
    {
        public required ScaleTransform Scale { get; init; }
        public required TranslateTransform Translate { get; init; }
        public required GraphiteSpring Spring { get; init; }
        public double Start { get; set; }
    }

    public static void Animate(UIElement knob, double to, bool animate)
    {
        var state = knob.GetValue(StateProperty) as KnobState;
        if (state is null || knob.RenderTransform is not TransformGroup)
        {
            var initialX = knob.RenderTransform is TranslateTransform existing && !existing.IsFrozen ? existing.X : 0.0;
            if (existingIsAnimatable(knob.RenderTransform))
                ((TranslateTransform)knob.RenderTransform).BeginAnimation(TranslateTransform.XProperty, null);

            var scale = new ScaleTransform(1, 1);
            var translate = new TranslateTransform(initialX, 0);
            var group = new TransformGroup();
            group.Children.Add(scale);
            group.Children.Add(translate);
            knob.RenderTransformOrigin = new Point(0.5, 0.5);
            knob.RenderTransform = group;

            KnobState? created = null;
            var spring = new GraphiteSpring(
                initialX,
                KoyWindowGraphite.ToggleSeconds,
                v =>
                {
                    translate.X = v;
                    if (created is { } s)
                    {
                        var span = Math.Abs(s.Spring.Target - s.Start);
                        var progress = span > 0.5 ? Math.Abs(v - s.Start) / span : 1.0;
                        scale.ScaleX = s.Spring.IsMoving ? KoyWindowGraphite.KnobScaleX(progress) : 1.0;
                    }
                },
                settled: () => scale.ScaleX = 1.0,
                restThreshold: 0.25,
                distance: KoyWindowGraphite.KnobTravel);

            created = new KnobState { Scale = scale, Translate = translate, Spring = spring, Start = initialX };
            knob.SetValue(StateProperty, created);
            state = created;
        }

        state.Start = state.Translate.X;
        if (animate)
            state.Spring.AnimateTo(to, KoyWindowGraphite.ToggleSeconds);
        else
            state.Spring.SnapTo(to);
    }

    private static bool existingIsAnimatable(Transform? t) => t is TranslateTransform tt && !tt.IsFrozen;
}
