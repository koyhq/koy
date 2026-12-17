using System.Windows;
using System.Windows.Input;

namespace Koy.App.Features.Wizard;

public partial class SetupWizardWindow : Window
{
    public SetupWizardViewModel ViewModel => (SetupWizardViewModel)DataContext;

    public SetupWizardWindow(SetupWizardViewModel? viewModel = null)
    {
        InitializeComponent();
        // Gerçek bulanıklık, koyu çerçeve, gölge ve köşeler DWM'den (Koy penceresiyle aynı).
        Koy.App.Resources.WindowFrame.Attach(this);
        DataContext = viewModel ?? new SetupWizardViewModel();

        ViewModel.Completed += () =>
        {
            DialogResult = true;
            Close();
        };
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
