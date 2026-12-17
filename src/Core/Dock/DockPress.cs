using Koy.Core.Animation;

namespace Koy.Core.Dock;

/// <summary>
/// Dock öğesine basınca simgenin geri bildirimi. Tek bir ilerleme değeri (0 = bırakılmış, 1 = tam basılı) yayla sürülür;
/// ölçek ve koyulaşma bundan türetilir. Ölçek, fare üstü büyütmesinden AYRI bir çarpandır (ikisi birbirini ezmez).
/// Hareket azaltmada ölçek hiç değişmez, yalnız renk (koyulaşma) değişir.
/// </summary>
public static class DockPress
{
    /// <summary>Tam basılıyken simgenin ölçeği.</summary>
    public const double PressedScale = 0.94;

    /// <summary>Tam basılıyken simgenin opaklığı (dock koyu yüzey olduğundan düşük opaklık koyulaşma verir).</summary>
    public const double PressedOpacity = 0.82;

    // Sıkı sönüm ve görünür hareketin sonundaki hız eşiği, bırakınca uzun süre kare çizmeyi önler.
    public static Spring CreateSpring() => new(0)
    {
        Stiffness = 1225,
        Damping = 60,
        VelocityThreshold = 0.3
    };

    public static void SetPressed(Spring spring, bool pressed, bool animate)
    {
        var target = pressed ? 1.0 : 0.0;
        if (!animate)
        {
            spring.SnapTo(target);
            return;
        }

        // Basıp bırakma aynı kareye denk gelse de ilk hız kalır. Seri tıklamalarda darbeleri toplama.
        if (pressed && spring.Target != target)
        {
            var speed = 36 * Math.Clamp(1 - spring.Value, 0, 1);
            spring.Kick(Math.Max(0, speed - spring.Velocity));
        }
        spring.Target = target;
    }

    /// <summary>Basma çarpanı: 1 (basılı değil) ile <see cref="PressedScale"/> arası; yayın aşımı doğal olarak çevreye taşar.</summary>
    public static double Scale(double progress, bool motionEnabled) =>
        motionEnabled ? 1.0 - (1.0 - PressedScale) * progress : 1.0;

    /// <summary>Simge opaklığı: ilerleme 0..1 aralığına kırpılır (aşım koyulaşmayı geçersiz kılmaz).</summary>
    public static double Opacity(double progress) =>
        1.0 - (1.0 - PressedOpacity) * Math.Clamp(progress, 0.0, 1.0);
}
