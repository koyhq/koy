using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Koy.App.Resources;
using Koy.Core.Appearance;

namespace Koy.App.Features.Settings.Graphite;

/// <summary>0.3 kenar menüsü: arama oyuğu, hızlı aramalar, "yalnız değişenler", altı sayfa, güncelleme ve Koy'dan çık.</summary>
public partial class KoyGraphiteSidebar : UserControl
{
    public KoyGraphiteSidebar()
    {
        InitializeComponent();
    }

    private KoyWindowViewModel? Vm => DataContext as KoyWindowViewModel;

    /// <summary>Sayfa düğmesine tıklanınca.</summary>
    public event Action<KoyGraphitePage>? NavigateRequested;

    /// <summary>Arama kutusunda Esc / Enter (pencere bugünkü işleyicisine bağlar).</summary>
    public event KeyEventHandler? SearchKeyDown;

    public TextBox Search => SearchBox;

    private RadioButton Button(KoyGraphitePage page) => page switch
    {
        KoyGraphitePage.Notch => NavNotch,
        KoyGraphitePage.Dock => NavDock,
        KoyGraphitePage.Appearance => NavAppearance,
        KoyGraphitePage.DisplaysShortcuts => NavDisplays,
        KoyGraphitePage.About => NavAbout,
        _ => NavGeneral
    };

    /// <summary>Seçili sayfanın düğmesini işaretler.</summary>
    public void Select(KoyGraphitePage page)
    {
        foreach (var p in KoyWindowGraphite.Order)
            Button(p).IsChecked = p == page;
    }

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        foreach (var page in KoyWindowGraphite.Order)
        {
            if (ReferenceEquals(Button(page), sender))
            {
                NavigateRequested?.Invoke(page);
                return;
            }
        }
    }

    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        SearchBox.PreviewKeyDown += (s, args) => SearchKeyDown?.Invoke(s, args);
    }

    private void Quick_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm && (sender as FrameworkElement)?.Tag is string key)
            vm.SettingsSearchQuery = Strings.Get(key);
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm)
            vm.SettingsSearchQuery = "";
        SearchBox.Focus();
    }

    private void ChangedOnlyLabel_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is TextBlock && Vm is { } vm)
            vm.ShowChangedOnly = !vm.ShowChangedOnly;
    }
}
