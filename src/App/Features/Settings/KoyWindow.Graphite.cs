using System.ComponentModel;
using Koy.App.Features.Settings.Graphite;
using Koy.App.Resources;

namespace Koy.App.Features.Settings;

/// <summary>
/// 0.3 Koy penceresi (önizleme bayrağı <c>AppearanceSettings.GraphiteWindow</c>, varsayılan kapalı). Bayrak açılınca
/// <see cref="KoyGraphiteLayout"/> pencereyi Grafit düzenine kurar, kapanınca söker; kapalıyken hiçbir Grafit öğesi
/// oluşturulmaz. Bu dosya yalnız bağlantı noktalarıdır, karar ve çizim <c>Graphite/</c> ile Core'da.
/// </summary>
public partial class KoyWindow
{
    private KoyGraphiteLayout? _graphite;
    private int _lastPageIndex;

    /// <summary>Grafit düzeni (bayrak açıkken); anlık görüntü ve ölçüm sahneleri okur.</summary>
    public KoyGraphiteLayout? Graphite => _graphite;

    private void SyncGraphite()
    {
        var want = ViewModel.KoyWindowGraphiteDesign;
        if (want == _graphite is not null)
            return;

        if (want)
        {
            _graphite = new KoyGraphiteLayout(
                new KoyGraphiteHost(this, PagesHost, ClassicSidebar, SidebarColumn, TitleBar, TitleBrand, BodyGrid, ContentScrollViewer, OpenResult, SettingsSearchBox_PreviewKeyDown),
                ViewModel);
            _graphite.Apply();
        }
        else
        {
            _graphite!.Remove();
            _graphite = null;
        }

        // Satırlar taşındı / geri döndü: arama dizini ve bölüm haritası yeniden kurulsun.
        _index = null;
        ApplyChangedMarks();
        if (ViewModel.ShowChangedOnly)
            _graphite?.OnShowChangedOnly(true);
        SyncExtensionsActive();
    }

    /// <summary>Grafit düzenine giden ViewModel değişimleri. Ele alındıysa true (bugünkü işleyici devam etmez).</summary>
    private bool OnGraphitePropertyChanged(PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(KoyWindowViewModel.KoyWindowGraphiteDesign):
                SyncGraphite();
                return true;
            case nameof(KoyWindowViewModel.SettingsSearchResults) or nameof(KoyWindowViewModel.IsSettingsSearching):
                _graphite?.OnSearchChanged();
                return false;
            case nameof(KoyWindowViewModel.ShowChangedOnly):
                _graphite?.OnShowChangedOnly(ViewModel.ShowChangedOnly);
                return false;
            case nameof(KoyWindowViewModel.DeveloperMode):
                _graphite?.UpdateSections();
                return false;
        }

        if (e.PropertyName != nameof(KoyWindowViewModel.SelectedPageIndex))
            return false;

        var previous = _lastPageIndex;
        _lastPageIndex = ViewModel.SelectedPageIndex;
        if (_graphite is null)
            return false;

        _graphite.OnPageChanged(previous, ViewModel.SelectedPageIndex);
        UpdateEmptyPageState();
        SyncExtensionsActive();
        // Aynı 0.3 sayfası içinde (Hakkında ↔ Gelişmiş listesi, Genel ↔ Performans) kaydırma ve solma yok.
        if (KoyGraphiteLayout.SamePage(previous, ViewModel.SelectedPageIndex))
            return true;

        ContentScrollViewer?.ScrollToTop();
        if (IsVisible)
            Motion.PageEnter(PagesHost);
        return true;
    }
}
