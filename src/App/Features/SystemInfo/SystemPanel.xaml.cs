using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Koy.App.Features.SystemInfo;

public partial class SystemPanel : UserControl
{
    private SystemStatsViewModel? _viewModel;

    public SystemPanel()
    {
        InitializeComponent();
        // ViewModel panelden uzun yaşar: abonelik yalnız panel yüklüyken durur.
        Loaded += (_, _) => Attach(DataContext as SystemStatsViewModel);
        Unloaded += (_, _) => Attach(null);
        DataContextChanged += (_, e) =>
        {
            if (IsLoaded)
                Attach(e.NewValue as SystemStatsViewModel);
        };
    }

    private void Attach(SystemStatsViewModel? viewModel)
    {
        if (_viewModel is not null)
            _viewModel.CleanMessageShown -= Announce;
        _viewModel = viewModel;
        if (_viewModel is not null)
            _viewModel.CleanMessageShown += Announce;
    }

    // LiveSetting tek başına yetmez, WPF'te olay elle yükseltilir; bağlama yeni metni yazsın diye sonraya bırakılır.
    private void Announce() => Dispatcher.InvokeAsync(
        () => UIElementAutomationPeer.FromElement(MemoryCaptionText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged),
        DispatcherPriority.Background);
}
