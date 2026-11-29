using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Koy.App.Features.Dock;

/// <summary>0.3 Grafit tam genişlik şerit (44 DIP). Öğe şeridi ve etkileşimi <see cref="DockItemsStrip"/>'tedir.</summary>
public partial class DockGraphiteBar : UserControl
{
    private DockViewModel? ViewModel => DataContext as DockViewModel;

    public DockGraphiteBar()
    {
        InitializeComponent();
    }

    // Orta sütunun gerçek genişliği bildirilir: simgeler yan bölümlere taşmadan sığacak biçimde küçülür.
    private void OnCenterSizeChanged(object sender, SizeChangedEventArgs e) => ViewModel?.ReportCenterWidth(e.NewSize.Width);

    private void OnStartRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        DockStartMenu.Open(ViewModel, (FrameworkElement)sender);
    }

    private void OnHoverEnter(object sender, MouseEventArgs e) => DockGraphiteHover.Enter(sender);

    private void OnHoverLeave(object sender, MouseEventArgs e) => DockGraphiteHover.Leave(sender);
}
