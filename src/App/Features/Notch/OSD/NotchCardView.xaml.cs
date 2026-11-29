using System.Windows.Controls;
using System.Windows.Input;

namespace Koy.App.Features.Notch.OSD;

public partial class NotchCardView : UserControl
{
    public NotchCardView()
    {
        InitializeComponent();
    }

    // Kartın üstüne basmak çentiği açmasın (çentiğin tıklama işleyicisine ulaşmaz).
    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

    // İmleç kart üzerindeyken otomatik kapanmayı duraklatır; ayrılınca kalan süreden devam eder.
    private void Card_MouseEnter(object sender, MouseEventArgs e) =>
        (DataContext as OsdIndicatorViewModel)?.PauseAutoDismiss();

    private void Card_MouseLeave(object sender, MouseEventArgs e) =>
        (DataContext as OsdIndicatorViewModel)?.ResumeAutoDismiss();

    private void Action_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        (DataContext as OsdIndicatorViewModel)?.RequestPrimaryAction();
        e.Handled = true;
    }

    private void Secondary_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        (DataContext as OsdIndicatorViewModel)?.RequestSecondaryAction();
        e.Handled = true;
    }

    private void Tertiary_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        (DataContext as OsdIndicatorViewModel)?.RequestTertiaryAction();
        e.Handled = true;
    }

    private void Dismiss_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        (DataContext as OsdIndicatorViewModel)?.RequestDismiss();
        e.Handled = true;
    }
}
