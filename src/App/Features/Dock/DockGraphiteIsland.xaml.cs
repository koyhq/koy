using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Koy.App.Resources;

namespace Koy.App.Features.Dock;

/// <summary>0.3 Grafit yüzen ada. Öğe şeridi ve etkileşimi <see cref="DockItemsStrip"/>'tedir (Grafit şablonuyla).</summary>
public partial class DockGraphiteIsland : UserControl
{
    public DockGraphiteIsland()
    {
        InitializeComponent();
    }

    // Olay işlenmiş sayılır: yoksa pencerenin kendi sağ tık menüsü (Ayarlar) da açılırdı.
    private void OnStartRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        DockStartMenu.Open(DataContext as DockViewModel, (FrameworkElement)sender);
    }

    private void OnHoverEnter(object sender, MouseEventArgs e) => DockGraphiteHover.Enter(sender);

    private void OnHoverLeave(object sender, MouseEventArgs e) => DockGraphiteHover.Leave(sender);
}

/// <summary>
/// Grafit dock'un sabit düğmeleri (Başlat, müzik, klasörler, son kullanılanlar, tepsi, Koy) için hover: düğmenin
/// <c>Tag</c>'i hangi hareketin ve etiketin kullanılacağını söyler. Uygulama simgeleri <see cref="DockItemsStrip"/>'ten gelir.
/// </summary>
internal static class DockGraphiteHover
{
    public static void Enter(object sender)
    {
        if (sender is FrameworkElement { Tag: string key, DataContext: DockViewModel vm } element && Resolve(vm.Graphite, key) is { } target)
            vm.Graphite.OnHover(target.Motion, target.Label, element);
    }

    public static void Leave(object sender)
    {
        if (sender is FrameworkElement { Tag: string key, DataContext: DockViewModel vm } && Resolve(vm.Graphite, key) is { } target)
            vm.Graphite.OnHoverEnd(target.Motion);
    }

    private static (DockGraphiteMotion Motion, string Label)? Resolve(DockGraphiteViewModel g, string key) => key switch
    {
        "start" => (g.StartMotion, Strings.StartMenu),
        "music" => (g.MusicMotion, Strings.Get("DockGraphiteMusicLabel")),
        "downloads" => (g.DownloadsMotion, Strings.Get("DockDownloads")),
        "recents" => (g.RecentsMotion, Strings.Get("RecentFiles")),
        "tray" => (g.TrayMotion, Strings.Get("SystemTray")),
        "koy" => (g.KoyMotion, Strings.Get("DockKoyMenu")),
        _ => null,
    };
}
