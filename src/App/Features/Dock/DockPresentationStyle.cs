using Koy.Core.Dock;

namespace Koy.App.Features.Dock;

/// <summary>
/// Dock simgelerinin rozet ve dikkat görünümü (ayardan bir kez türetilir, öğeler paylaşır). Kararlar Core'dadır
/// (<see cref="DockPresentationMath"/>); gösterge ve rozet XAML'de tema vurgusuyla (DynamicResource KoyAccent) çizilir:
/// böylece vurgu rengi tema değişince canlı güncellenir.
/// </summary>
public sealed class DockPresentationStyle
{
    public static readonly DockPresentationStyle Default = From(new Koy.Core.Settings.DockSettings());

    /// <summary>Dikkat bekleyen uygulamanın yanıp sönmesi gösterilir (tam genişlikte Windows "yanıp sönmeyi göster" ayarı).</summary>
    public bool ShowAttention { get; private init; } = true;

    public bool ShowBadges { get; private init; }
    public DockBadgeStyle BadgeStyle { get; private init; }
    public bool BadgeDotOnly => BadgeStyle == DockBadgeStyle.DotOnly;

    public static DockPresentationStyle From(Koy.Core.Settings.DockSettings dock) => new()
    {
        ShowAttention = dock.Style != DockStyleMode.FullWidth || dock.TaskbarShowFlashing,
        ShowBadges = dock.ShowBadges,
        BadgeStyle = dock.BadgeStyle
    };
}
