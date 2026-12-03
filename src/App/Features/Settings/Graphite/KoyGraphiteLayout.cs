using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Koy.App.Resources;
using Koy.Core.Appearance;

namespace Koy.App.Features.Settings.Graphite;

/// <summary>Koy penceresinin Grafit düzeninin kurulduğu öğeler (KoyWindow.xaml'deki adlı öğeler).</summary>
public sealed record KoyGraphiteHost(
    Window Window,
    Panel PagesHost,
    FrameworkElement ClassicSidebar,
    ColumnDefinition SidebarColumn,
    Border TitleBar,
    FrameworkElement TitleBrand,
    Grid BodyGrid,
    ScrollViewer ContentScroll,
    Action<SettingsSearchResult> OpenResult,
    KeyEventHandler SearchKeys);

/// <summary>
/// 0.3 Koy penceresini bugünkü pencerenin üstüne kurar ve geri söker. Sayfalar (PagesHost çocukları) aynı dizinlerde kalır;
/// yalnız gruplanır (<see cref="KoyWindowGraphite.Sections"/>), alt sekmeler sayfanın açılır Gelişmiş bölümüne taşınır,
/// Çentik / Dock / Görünüm'ün üstüne canlı önizleme ve seçenek kartları eklenir, kenar menüsü ve arama sonuçları Grafit
/// sürümleriyle değişir. Her adım bir geri alma kaydı bırakır: bayrak kapanınca pencere ilk hâline döner (anlık görüntüler
/// kapalı bayrakta piksel piksel aynı). Grafit öğeleri yalnız bayrak açıkken oluşturulur.
/// </summary>
public sealed class KoyGraphiteLayout
{
    private readonly KoyGraphiteHost _host;
    private readonly KoyWindowViewModel _vm;
    private readonly List<Action> _undo = [];
    private readonly List<KoyGraphiteExpander> _expanders = [];
    private readonly List<KoyGraphitePageTop> _tops = [];
    private readonly List<FrameworkElement> _generalTops = [];
    private readonly HashSet<KoyGraphiteExpander> _openedByFilter = [];
    private KoyGraphiteSidebar? _sidebar;
    private KoyGraphiteSearchView? _search;
    private KoyGraphiteExpander? _advancedList;

    public KoyGraphiteLayout(KoyGraphiteHost host, KoyWindowViewModel vm)
    {
        _host = host;
        _vm = vm;
    }

    /// <summary>Seçili 0.3 sayfası.</summary>
    public KoyGraphitePage Page => KoyWindowGraphite.PageOf(_vm.SelectedPageIndex);

    /// <summary>Bütün açılır bölümler (sayfalardaki Gelişmiş ve Hakkında'daki geliştirici listesi).</summary>
    public IEnumerable<KoyGraphiteExpander> Expanders => _advancedList is null ? _expanders : _expanders.Append(_advancedList);

    /// <summary>Çentik, Dock ve Görünüm sayfalarının üst bölümü (anlık görüntü ve ölçüm için).</summary>
    public IReadOnlyList<KoyGraphitePageTop> Tops => _tops;

    /// <summary>Sayfa üstündeki önizleme ve seçenek kartları ("Yalnız değişenler" açıkken gizlenir).</summary>
    public void SetPageTopsVisible(bool visible)
    {
        var visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        foreach (var top in _tops)
            top.Visibility = visibility;
        foreach (var generalTop in _generalTops)
            generalTop.Visibility = visibility;
    }

    public KoyGraphiteSidebar? Sidebar => _sidebar;

    public void Apply()
    {
        var root = (FrameworkElement)_host.Window.Content;
        KoyGraphiteLook.SetIsGraphite(root, true);
        _undo.Add(() => root.ClearValue(KoyGraphiteLook.IsGraphiteProperty));

        KoyGraphiteResources.Apply(_host.Window);
        ThemeManager.Applied += OnThemeApplied;
        _undo.Add(() =>
        {
            ThemeManager.Applied -= OnThemeApplied;
            KoyGraphiteResources.Remove(_host.Window);
        });

        ApplyShell();
        ApplyPages();
        ApplySearch();

        OnPageChanged(_vm.SelectedPageIndex, _vm.SelectedPageIndex);
    }

    public void Remove()
    {
        for (var i = _undo.Count - 1; i >= 0; i--)
            _undo[i]();
        _undo.Clear();
        _expanders.Clear();
        _tops.Clear();
        _openedByFilter.Clear();
        _advancedList = null;
        _sidebar = null;
        _search = null;
    }

    // ---- Kabuk: kenar menüsü, sütun, başlık çubuğu ----

    private void ApplyShell()
    {
        var parent = (Panel)_host.ClassicSidebar.Parent;
        var sidebar = new KoyGraphiteSidebar();
        Grid.SetColumn(sidebar, 0);
        parent.Children.Insert(parent.Children.IndexOf(_host.ClassicSidebar) + 1, sidebar);
        sidebar.NavigateRequested += Navigate;
        sidebar.SearchKeyDown += _host.SearchKeys;
        _sidebar = sidebar;
        var classicVisibility = _host.ClassicSidebar.ReadLocalValue(UIElement.VisibilityProperty);
        _host.ClassicSidebar.Visibility = Visibility.Collapsed;
        _undo.Add(() =>
        {
            parent.Children.Remove(sidebar);
            Restore(_host.ClassicSidebar, UIElement.VisibilityProperty, classicVisibility);
        });

        var width = _host.SidebarColumn.Width;
        _host.SidebarColumn.Width = new GridLength(KoyWindowGraphite.SidebarWidth);
        _undo.Add(() => _host.SidebarColumn.Width = width);

        // Marka kenar menüsüne geçer; başlık çubuğu içerikle aynı ada tonunda.
        var brand = _host.TitleBrand.ReadLocalValue(UIElement.VisibilityProperty);
        _host.TitleBrand.Visibility = Visibility.Collapsed;
        _host.TitleBar.SetResourceReference(Border.BackgroundProperty, "KoyBgWindow");
        _undo.Add(() =>
        {
            Restore(_host.TitleBrand, UIElement.VisibilityProperty, brand);
            _host.TitleBar.SetResourceReference(Border.BackgroundProperty, "KoyBgShell");
        });

        // Yarı saydam KoyBgWindow çift boyanıp "Varsayılana döndür" butonunun köşelerinde dikdörtgen izi bırakmasın.
        if (_host.Window.FindName("ResetPageHost") is Panel resetHost)
        {
            var resetBg = resetHost.ReadLocalValue(Panel.BackgroundProperty);
            resetHost.Background = Brushes.Transparent;
            _undo.Add(() => Restore(resetHost, Panel.BackgroundProperty, resetBg));
        }
    }

    // ---- Sayfalar: gruplama, başlıklar, Gelişmiş bölümleri, önizlemeler ----

    private void ApplyPages()
    {
        var host = _host.PagesHost;
        var grid = host as Grid;
        for (var i = 0; i < host.Children.Count; i++)
        {
            if (host.Children[i] is not FrameworkElement page)
                continue;

            var binding = BindingOperations.GetBindingBase(page, UIElement.VisibilityProperty);
            var index = i;
            if (grid is not null)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(page, index);
            }
            _undo.Add(() =>
            {
                page.ClearValue(Grid.RowProperty);
                if (binding is not null)
                    BindingOperations.SetBinding(page, UIElement.VisibilityProperty, binding);
                else
                    page.ClearValue(UIElement.VisibilityProperty);
            });

            if (RootPanel(page) is not { } panel)
                continue;

            ApplyTitle(index, panel);
            if (KoyWindowGraphite.MovesSubTabsToAdvanced(index))
                ApplyAdvanced(page, panel);
            if (index == KoyWindowPageIndex.General)
            {
                ApplyGeneralCard(panel);
                HideGeneralDuplicates(page);
            }
            if (index == KoyWindowPageIndex.Performance)
                ApplyPerformanceLayout(panel, page);
            if (index == KoyWindowPageIndex.Displays)
                ApplyDisplaysWallpaper(page);
            if (index == KoyWindowPageIndex.Shortcuts)
                ApplyShortcutsAdvanced(page, panel);
            if (index == KoyWindowGraphite.PrimaryIndex(KoyWindowGraphite.PageOf(index)) && KoyWindowGraphite.HasLivePreview(KoyWindowGraphite.PageOf(index)))
                ApplyTop(index, panel);
        }

        if (grid is not null)
            _undo.Add(() => grid.RowDefinitions.Clear());

        ApplyAdvancedList();
    }

    private void ApplyTitle(int index, Panel panel)
    {
        var titleStyle = Application.Current?.TryFindResource("PageTitleStyle") as Style;
        if (panel.Children.OfType<TextBlock>().FirstOrDefault(t => t.Style == titleStyle && titleStyle is not null) is not { } title)
            return;

        var page = KoyWindowGraphite.PageOf(index);
        if (index == KoyWindowGraphite.PrimaryIndex(page))
        {
            // Sayfanın asıl bölümünün başlığı 0.3 sayfasının adı olur (Ekranlar → Ekranlar ve kısayollar).
            var original = BindingOperations.GetBindingBase(title, TextBlock.TextProperty);
            title.SetBinding(TextBlock.TextProperty, new Binding($"[{NavKey(page)}]") { Source = Loc.Instance });
            _undo.Add(() =>
            {
                if (original is not null)
                    BindingOperations.SetBinding(title, TextBlock.TextProperty, original);
            });
            return;
        }

        // Gelişmiş listesinin başlığı ve alt başlığı açılır bölümün başlığında zaten yazıyor.
        if (index == KoyWindowPageIndex.Advanced)
        {
            var subtitleStyle = Application.Current?.TryFindResource("PageSubtitleStyle") as Style;
            var hidden = panel.Children.OfType<TextBlock>().Where(t => t == title || t.Style == subtitleStyle && subtitleStyle is not null).ToList();
            foreach (var t in hidden)
            {
                var local = t.ReadLocalValue(UIElement.VisibilityProperty);
                t.Visibility = Visibility.Collapsed;
                _undo.Add(() => Restore(t, UIElement.VisibilityProperty, local));
            }
            return;
        }

        // Ek bölümün (Performans, Eklentiler, Kısayollar, Dikte) başlığı bölüm başlığına iner.
        var style = title.Style;
        title.Style = SectionTitleStyle(style);
        _undo.Add(() => title.Style = style);
    }

    private void ApplyAdvanced(FrameworkElement page, Panel panel)
    {
        if (page.FindName("SubTabBar") is not FrameworkElement bar || panel.Children.IndexOf(bar) is var at && at < 0)
            return;

        var moved = panel.Children.Cast<UIElement>().Skip(at).ToList();
        foreach (var element in moved)
            panel.Children.Remove(element);

        var expander = new KoyGraphiteExpander(() => SubTabSummary(bar));
        var body = expander.CreateInnerBody();
        foreach (var element in moved)
            body.Children.Add(element);
        panel.Children.Insert(at, expander);
        _expanders.Add(expander);

        _undo.Add(() =>
        {
            body.Children.Clear();
            panel.Children.Remove(expander);
            for (var i = 0; i < moved.Count; i++)
                panel.Children.Insert(at + i, moved[i]);
            expander.DetachBody();
        });
    }

    private void ApplyGeneralCard(Panel panel)
    {
        var card = new KoyGraphiteGeneralCard(_vm);
        var quick = new KoyGraphiteGeneralQuickCard(_vm);
        var subtitleStyle = Application.Current?.TryFindResource("PageSubtitleStyle") as Style;
        var after = panel.Children.OfType<TextBlock>().LastOrDefault(t => t.Style == subtitleStyle && subtitleStyle is not null)
                    ?? panel.Children.OfType<TextBlock>().FirstOrDefault();
        var at = after is null ? 0 : panel.Children.IndexOf(after) + 1;
        panel.Children.Insert(at, card);
        panel.Children.Insert(at + 1, quick);
        _generalTops.Add(card);
        _generalTops.Add(quick);
        _undo.Add(() =>
        {
            _generalTops.Remove(quick);
            _generalTops.Remove(card);
            panel.Children.Remove(quick);
            panel.Children.Remove(card);
        });
    }

    private void HideGeneralDuplicates(FrameworkElement generalPage)
    {
        if (generalPage.FindName("SubTab0") is not FrameworkElement sub0)
            return;

        string[] names = ["StartupHeader", "RunAtStartupRow", "HideWindowsTaskbarRow", "LanguageHeader", "InterfaceLanguageRow", "AutoCheckUpdatesRow"];
        foreach (var name in names)
        {
            if (sub0.FindName(name) is not FrameworkElement el)
                continue;
            var local = el.ReadLocalValue(UIElement.VisibilityProperty);
            el.Visibility = Visibility.Collapsed;
            _shownElsewhere.Add(el);
            _undo.Add(() => Restore(el, UIElement.VisibilityProperty, local));
        }
        _undo.Add(_shownElsewhere.Clear);
    }

    // Genel'de çift olduğu için gizlenen satırlar: ayar sayfanın üstündeki hızlı kartta duruyor (arama yine Genel'e götürür).
    private readonly HashSet<FrameworkElement> _shownElsewhere = [];

    /// <summary>Öğe, ayarı sayfada başka yerde (hızlı kart) gösterildiği için mi gizli (arama erişilebilir sayar).</summary>
    public bool IsShownElsewhere(FrameworkElement element) => _shownElsewhere.Contains(element);

    // Performans bölümü Genel'in altında ikinci sayfa gibi durmaz: Pil tasarrufu hızlı kartta, Hava yenileme + bilgi kutusu Gelişmiş'te.
    private void ApplyPerformanceLayout(Panel perfPanel, FrameworkElement perfPage)
    {
        if (_host.PagesHost.Children.Count > KoyWindowPageIndex.General
            && _host.PagesHost.Children[KoyWindowPageIndex.General] is FrameworkElement generalPage
            && generalPage.FindName("SubTab0") is FrameworkElement sub0
            && RootPanel(sub0) is { } targetPanel)
        {
            string[] names = ["DataHeader", "WeatherRefreshRow", "IdleNotice"];
            var moved = new List<(UIElement Element, int OriginalIndex)>();
            foreach (var name in names)
            {
                if (perfPage.FindName(name) is UIElement el && perfPanel.Children.IndexOf(el) is var idx && idx >= 0)
                    moved.Add((el, idx));
            }

            foreach (var (el, _) in moved)
            {
                perfPanel.Children.Remove(el);
                targetPanel.Children.Add(el);
            }

            if (moved.Count > 0)
            {
                _undo.Add(() =>
                {
                    for (var i = moved.Count - 1; i >= 0; i--)
                        targetPanel.Children.Remove(moved[i].Element);
                    foreach (var (el, idx) in moved.OrderBy(m => m.OriginalIndex))
                        perfPanel.Children.Insert(Math.Min(idx, perfPanel.Children.Count), el);
                });
            }
        }

        var local = perfPanel.ReadLocalValue(UIElement.VisibilityProperty);
        perfPanel.Visibility = Visibility.Collapsed;
        // Pil tasarrufu satırı Genel'deki hızlı kartta gösterildiği için panel gizli olsa da arama erişebilir.
        _shownElsewhere.Add(perfPanel);
        _undo.Add(() => Restore(perfPanel, UIElement.VisibilityProperty, local));
    }

    private void ApplyShortcutsAdvanced(FrameworkElement page, Panel panel)
    {
        if (page.FindName("MouseHeader") is not UIElement header || panel.Children.IndexOf(header) is var at && at < 0)
            return;

        var moved = panel.Children.Cast<UIElement>().Skip(at).ToList();
        foreach (var element in moved)
            panel.Children.Remove(element);

        var expander = new KoyGraphiteExpander(() => $"{Strings.Get("MouseHeader")}, {Strings.Get("CornersHeader")}");
        var body = expander.CreateInnerBody();
        foreach (var element in moved)
            body.Children.Add(element);
        panel.Children.Insert(at, expander);
        _expanders.Add(expander);

        _undo.Add(() =>
        {
            body.Children.Clear();
            panel.Children.Remove(expander);
            for (var i = 0; i < moved.Count; i++)
                panel.Children.Insert(at + i, moved[i]);
            expander.DetachBody();
        });
    }

    private void ApplyDisplaysWallpaper(FrameworkElement page)
    {
        if (page.FindName("SchemaItems") is not FrameworkElement schema || schema.Parent is not Border border)
            return;

        var bg = border.ReadLocalValue(Border.BackgroundProperty);
        var brush = border.ReadLocalValue(Border.BorderBrushProperty);
        var radius = border.ReadLocalValue(Border.CornerRadiusProperty);

        border.CornerRadius = new CornerRadius(16);
        border.Background = GraphiteShapes.WarmWallpaper;
        border.BorderBrush = KoyGraphiteResources.Solid("#1FFFFFFF");
        _undo.Add(() =>
        {
            Restore(border, Border.BackgroundProperty, bg);
            Restore(border, Border.BorderBrushProperty, brush);
            Restore(border, Border.CornerRadiusProperty, radius);
        });
    }

    private void ApplyTop(int index, Panel panel)
    {
        KoyGraphitePageTop top = index switch
        {
            KoyWindowPageIndex.Notch => new NotchPageTop(_vm),
            KoyWindowPageIndex.Dock => new DockPageTop(_vm),
            _ => new AppearancePageTop(_vm),
        };

        var subtitleStyle = Application.Current?.TryFindResource("PageSubtitleStyle") as Style;
        var after = panel.Children.OfType<TextBlock>().LastOrDefault(t => t.Style == subtitleStyle && subtitleStyle is not null)
                    ?? panel.Children.OfType<TextBlock>().FirstOrDefault();
        var at = after is null ? 0 : panel.Children.IndexOf(after) + 1;
        panel.Children.Insert(at, top);
        _tops.Add(top);
        _undo.Add(() =>
        {
            panel.Children.Remove(top);
            top.Dispose();
        });
    }

    // Hakkında'nın altındaki açılır bölüm: geliştirici kipinin Gelişmiş listesi (eski sayfa 9) gövdesidir.
    private void ApplyAdvancedList()
    {
        var host = _host.PagesHost;
        if (host.Children.Count <= KoyWindowPageIndex.Advanced
            || host.Children[KoyWindowPageIndex.About] is not FrameworkElement about
            || host.Children[KoyWindowPageIndex.Advanced] is not FrameworkElement list
            || RootPanel(about) is not { } panel)
            return;

        var expander = new KoyGraphiteExpander(() => Strings.Get("AdvancedSubtitle"));
        expander.AttachBody(list);
        expander.Expanding += () =>
        {
            // Liste yalnız sayfası seçiliyken kurulur (KoyWindowViewModel.RebuildAdvancedRows); ölçmeden önce kurulsun.
            if (_vm.SelectedPageIndex != KoyWindowPageIndex.Advanced)
                _vm.SelectPage(KoyWindowPageIndex.Advanced);
        };
        expander.BodyShownChanged += () =>
        {
            UpdateSections();
            if (!expander.IsBodyShown && _vm.SelectedPageIndex == KoyWindowPageIndex.Advanced)
                _vm.SelectPage(KoyWindowPageIndex.About);
        };
        panel.Children.Add(expander);
        _advancedList = expander;
        _undo.Add(() =>
        {
            panel.Children.Remove(expander);
            expander.DetachBody();
        });
    }

    // ---- Arama ----

    private void ApplySearch()
    {
        var search = new KoyGraphiteSearchView(_host.OpenResult, () => _vm.SettingsSearchQuery = "");
        Grid.SetColumn(search, 1);
        _host.BodyGrid.Children.Add(search);
        _search = search;
        _undo.Add(() =>
        {
            _host.BodyGrid.Children.Remove(search);
            _host.ContentScroll.ClearValue(UIElement.VisibilityProperty);
        });
    }

    /// <summary>Arama sonuçları değişince: içerik alanında rozetli liste.</summary>
    public void OnSearchChanged()
    {
        if (_search is null)
            return;

        if (!_vm.IsSettingsSearching)
        {
            _search.Visibility = Visibility.Collapsed;
            _host.ContentScroll.ClearValue(UIElement.VisibilityProperty);
            return;
        }

        var hits = _vm.SettingsSearchResults.Select(r => new GraphiteSearchHit(r.Title, r.Row.Entry.Description, BadgeFor(r.Row), r)).ToList();
        _search.Show(_vm.SettingsSearchQuery, hits);
        _search.Visibility = Visibility.Visible;
        _host.ContentScroll.Visibility = Visibility.Collapsed;
    }

    /// <summary>Rozet metni: "Çentik", "Çentik › Gelişmiş", "Hakkında › Gelişmiş".</summary>
    public string BadgeFor(SettingsRow row)
    {
        var (page, advanced) = KoyWindowGraphite.Badge(row.PageIndex, KoyGraphiteExpander.IsInside(row.Element, _expanders));
        var name = Strings.Get(NavKey(page));
        return advanced ? name + " › " + Strings.Get("NavAdvanced") : name;
    }

    /// <summary>Öğe bir Gelişmiş bölümünün gövdesi mi (arama, kapalı gövdedeki satırı erişilebilir sayar).</summary>
    public bool IsExpanderBody(DependencyObject element) => KoyGraphiteExpander.IsBody(element, _expanders);

    /// <summary>Arama sonucuna gidilirken satırın içinde durduğu Gelişmiş bölümlerini animasyonsuz açar.</summary>
    public void Reveal(FrameworkElement row)
    {
        KoyGraphiteExpander.RevealAncestors(row, Expanders);
        UpdateSections();
    }

    /// <summary>
    /// Belirli bir alt sekmeye derin bağlantı (Ana sayfadaki "Kart ayarları", "Konum seç"): alt sekmeler kapalı Gelişmiş
    /// bölümünde durduğundan bölüm animasyonsuz açılır ve sekme çubuğu görünür alana getirilir; yoksa kullanıcı yalnız
    /// önizleme ve kartları görürdü.
    /// </summary>
    public void RevealSubTabs(int classicIndex)
    {
        var host = _host.PagesHost;
        if (classicIndex < 0 || classicIndex >= host.Children.Count || host.Children[classicIndex] is not FrameworkElement page
            || page.FindName("SubTabBar") is not FrameworkElement bar)
            return;

        KoyGraphiteExpander.RevealAncestors(bar, Expanders);
        UpdateSections();
        _host.Window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => bar.BringIntoView());
    }

    // ---- Durum ----

    /// <summary>Sayfa değişince: menü işareti, bölüm görünürlüğü; Genel'de bellek göstergesi tazelenir, ek bölüme gidildiyse oraya kaydırılır.</summary>
    public void OnPageChanged(int previous, int current)
    {
        _sidebar?.Select(Page);
        UpdateSections();
        if (Page == KoyGraphitePage.General)
            _vm.RefreshMemory();

        if (current != KoyWindowGraphite.PrimaryIndex(Page) && current != KoyWindowPageIndex.Advanced
            && current >= 0 && current < _host.PagesHost.Children.Count && _host.PagesHost.Children[current] is FrameworkElement section)
            _host.Window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => section.BringIntoView());
        _ = previous;
    }

    /// <summary>İki dizin aynı 0.3 sayfasında mı (sayfa geçişi sayılmaz: kaydırma ve solma yok).</summary>
    public static bool SamePage(int a, int b) => KoyWindowGraphite.PageOf(a) == KoyWindowGraphite.PageOf(b);

    /// <summary>Bölüm şu an görünür mü (Eklentiler sayfasının canlılığı için).</summary>
    public bool IsSectionShown(int classicIndex) =>
        KoyWindowGraphite.IsSectionVisible(classicIndex, Page, _vm.DeveloperMode, _advancedList?.IsBodyShown ?? false);

    public void UpdateSections()
    {
        var host = _host.PagesHost;
        for (var i = 0; i < host.Children.Count; i++)
            host.Children[i].Visibility = IsSectionShown(i) ? Visibility.Visible : Visibility.Collapsed;

        if (_advancedList is not null)
        {
            _advancedList.Visibility = _vm.DeveloperMode ? Visibility.Visible : Visibility.Collapsed;
            if (!_vm.DeveloperMode && _advancedList.IsExpanded)
                _advancedList.Collapse(animate: false);
        }
    }

    /// <summary>"Yalnız değişenler" açıkken bütün Gelişmiş bölümleri açılır (bugün bütün alt sekmeler birlikte görünür); kapanınca o yüzden açılanlar kapanır.</summary>
    public void OnShowChangedOnly(bool on)
    {
        if (on)
        {
            foreach (var expander in _expanders.Where(e => !e.IsExpanded))
            {
                expander.Expand(animate: false);
                _openedByFilter.Add(expander);
            }
            return;
        }

        foreach (var expander in _openedByFilter)
            expander.Collapse(animate: false);
        _openedByFilter.Clear();
    }

    private void Navigate(KoyGraphitePage page)
    {
        _vm.SelectPage(KoyWindowGraphite.PrimaryIndex(page));
        _host.ContentScroll.ScrollToTop();
    }

    private void OnThemeApplied() => KoyGraphiteResources.Apply(_host.Window);

    // ---- Yardımcılar ----

    private static Panel? RootPanel(FrameworkElement page) => (page as ContentControl)?.Content as Panel;

    public static string NavKey(KoyGraphitePage page) => page switch
    {
        KoyGraphitePage.Notch => "NavNotch",
        KoyGraphitePage.Dock => "NavDock",
        KoyGraphitePage.Appearance => "NavAppearance",
        KoyGraphitePage.DisplaysShortcuts => "NavDisplaysShortcuts",
        KoyGraphitePage.About => "NavAbout",
        _ => "NavGeneral"
    };

    // Alt sekme adlarından özet ("Davranış, Görseller, Paneller, Arama"); dil değişince anahtardan yeniden okunur.
    private static string SubTabSummary(FrameworkElement bar)
    {
        var names = new List<string>();
        foreach (var rb in Descendants(bar).OfType<RadioButton>())
        {
            var path = BindingOperations.GetBinding(rb, ContentControl.ContentProperty)?.Path?.Path;
            if (path is { Length: > 2 } && path[0] == '[' && path[^1] == ']')
                names.Add(Strings.Get(path[1..^1]));
            else if (rb.Content is string s)
                names.Add(s);
        }

        return string.Join(", ", names);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var d in Descendants(child))
                yield return d;
        }
    }

    private static Style? _sectionTitle;

    private static Style SectionTitleStyle(Style? basedOn)
    {
        if (_sectionTitle is not null)
            return _sectionTitle;
        var style = new Style(typeof(TextBlock), basedOn);
        style.Setters.Add(new Setter(TextBlock.FontSizeProperty, 16.0));
        style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 26, 0, 0)));
        style.Seal();
        return _sectionTitle = style;
    }

    private static void Restore(DependencyObject d, DependencyProperty property, object local)
    {
        if (local == DependencyProperty.UnsetValue)
            d.ClearValue(property);
        else
            d.SetValue(property, local);
    }
}
