using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Koy.Core.Animation;
using Koy.Core.Dock;

namespace Koy.App.Features.Dock;

/// <summary>
/// Grafit dock'ta bir simgenin (uygulama, Başlat, tepsi, Koy…) hareket durumu: hover yükselmesi, açılış zıplaması,
/// gösterge genişliği (nokta → çizgi) ve tam genişlikteki etkin hap. Kararlar <see cref="DockGraphite"/>'te; yaylar
/// kritik sönümlü (geri sekmesiz). Grafit çizilmezken (dikey tam genişlik) hiç adım atılmaz, değerler sıfırda kalır.
/// </summary>
public sealed class DockGraphiteMotion : ObservableObject
{
    private readonly Spring _lift = CriticalSpring(0, DockGraphite.LiftStiffness, 0.05, 1);
    private readonly Spring _indicator = CriticalSpring(DockGraphite.IndicatorDotWidth, DockGraphite.IndicatorStiffness, 0.05, 1);
    private readonly Spring _active = CriticalSpring(0, DockGraphite.IndicatorStiffness, 0.004, 0.05);

    // Zıplama başlamadıysa negatif; başladıysa geçen süre (sn).
    private double _bounceElapsed = -1;
    private (double X, double Y) _direction = (0, -1);
    private double _indicatorOpacity;

    private static Spring CriticalSpring(double initial, double stiffness, double rest, double velocity) =>
        new(initial) { Stiffness = stiffness, Damping = 2 * Math.Sqrt(stiffness), RestThreshold = rest, VelocityThreshold = velocity };

    private double Offset => _lift.Value + DockGraphite.BounceHeight(_bounceElapsed);

    /// <summary>Ekran ölçeği: yükselme tam piksele oturur (simge her karede yeniden örneklenmez, bulanıklaşmaz).</summary>
    public double PixelScale { get; set; } = 1;

    /// <summary>Simgenin yükselme kayması (DIP): ekran ortasına doğru, tam pikselde.</summary>
    public double LiftX => PixelSnap.Round(_direction.X * Offset, PixelScale);
    public double LiftY => PixelSnap.Round(_direction.Y * Offset, PixelScale);

    /// <summary>Gösterge genişliği (DIP): 5 nokta, 16 çizgi.</summary>
    public double IndicatorWidth => _indicator.Value;

    /// <summary>Göstergenin saydamlığı: çalışmayan uygulamada 0.</summary>
    public double IndicatorOpacity => _indicatorOpacity;

    /// <summary>Etkin hap ilerlemesi (0..1): tam genişlikte ad ve kabarık hap bununla açılır.</summary>
    public double ActiveProgress => Math.Clamp(_active.Value, 0, 1);

    public double NameMaxWidth => DockGraphite.ActiveNameMaxWidth * ActiveProgress;

    /// <summary>Hap iç boşluğu: simgenin çevresinde 3, açıkken sağda adın arkasında 12 (tasarım 2 + 9).</summary>
    public Thickness PillPadding => new(3, 3, 3 + 9 * ActiveProgress, 3);

    /// <summary>Simge ile ad arası (tasarım 7 DIP), hap açıldıkça.</summary>
    public Thickness NameMargin => new(7 * ActiveProgress, 0, 0, 0);

    /// <summary>Ad hiç görünmüyorsa çizilmez (kapalı hapta metin ölçümü yapılmaz).</summary>
    public bool HasName => ActiveProgress > 0.01;

    /// <summary>Hareket sürüyor mu (kare çizmek gerekiyor mu).</summary>
    public bool IsMoving => !_lift.IsAtRest || !_indicator.IsAtRest || !_active.IsAtRest || _bounceElapsed >= 0;

    public void SetDirection((double X, double Y) direction)
    {
        _direction = direction;
        NotifyLift();
    }

    /// <summary>Üstüne gelindi / ayrıldı. Hareket azaltmada yükselme anında olur.</summary>
    public void SetHover(bool hovered, bool animate)
    {
        _lift.Target = hovered ? DockGraphite.HoverLiftDip : 0;
        if (!animate)
        {
            _lift.SnapTo(_lift.Target);
            NotifyLift();
        }
    }

    /// <summary>Çalışma ve etkinlik durumu: gösterge ve etkin hap hedefleri. <paramref name="animate"/> false ise anında.</summary>
    public void SetState(bool running, bool active, bool animate)
    {
        _indicator.Target = DockGraphite.IndicatorWidth(running, active);
        _active.Target = running && active ? 1 : 0;
        var opacity = DockGraphite.IndicatorOpacity(running);
        if (opacity != _indicatorOpacity)
        {
            _indicatorOpacity = opacity;
            OnPropertyChanged(nameof(IndicatorOpacity));
        }

        if (!animate)
        {
            _indicator.SnapTo(_indicator.Target);
            _active.SnapTo(_active.Target);
            NotifyState();
        }
    }

    /// <summary>Tek zıplamayı başlatır (kapalı uygulamaya tıklandı).</summary>
    public void StartBounce()
    {
        _bounceElapsed = 0;
    }

    /// <summary>Durumu <paramref name="dt"/> saniye ilerletir. Hareket sürüyorsa true döner.</summary>
    public bool Step(double dt)
    {
        var liftMoving = !_lift.IsAtRest;
        var bouncing = _bounceElapsed >= 0;
        if (liftMoving)
            _lift.Step(dt);
        if (bouncing)
        {
            _bounceElapsed += dt;
            if (_bounceElapsed >= DockGraphite.BounceSeconds)
                _bounceElapsed = -1;
        }

        if (liftMoving || bouncing)
            NotifyLift();

        // Yalnız hareket eden yay bildirir: hap ve ad (MaxWidth, Margin) yerleşimi değiştirir, gösterge yayı yürürken
        // onları tazelemek boşuna yerleşim geçişi demek.
        if (!_indicator.IsAtRest)
        {
            _indicator.Step(dt);
            OnPropertyChanged(nameof(IndicatorWidth));
        }

        if (!_active.IsAtRest)
        {
            _active.Step(dt);
            NotifyActive();
        }

        return IsMoving;
    }

    private void NotifyLift()
    {
        OnPropertyChanged(nameof(LiftX));
        OnPropertyChanged(nameof(LiftY));
    }

    private void NotifyState()
    {
        OnPropertyChanged(nameof(IndicatorWidth));
        NotifyActive();
    }

    private void NotifyActive()
    {
        OnPropertyChanged(nameof(ActiveProgress));
        OnPropertyChanged(nameof(NameMaxWidth));
        OnPropertyChanged(nameof(PillPadding));
        OnPropertyChanged(nameof(NameMargin));
        OnPropertyChanged(nameof(HasName));
    }
}
