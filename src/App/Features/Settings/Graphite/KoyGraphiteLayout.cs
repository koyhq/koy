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
    ColumnDefinition SidebarColumn,
    Border TitleBar,
    FrameworkElement TitleBrand,
    Grid BodyGrid,
    ScrollViewer ContentScroll,
    Action<SettingsSearchResult> OpenResult,
    KeyEventHandler SearchKeys);

/// <summary>
/// 0.3 Koy penceresini KoyWindow.xaml'deki sayfaların üstüne kurar (pencere ilk oluşturulunca bir kez). Sayfalar (PagesHost
/// çocukları) aynı dizinlerde kalır; yalnız gruplanır (<see cref="KoyWindowGraphite.Sections"/>), alt sayfalar doğrudan
/// konu adıyla açılır, Çentik / Dock / Görünüm'ün üstüne canlı önizleme ve seçenek kartları eklenir, kenar
/// menüsü ve arama sonuçları Grafit sürümleriyle değişir.
/// </summary>
public sealed class KoyGraphiteLayout
{
    private readonly KoyGraphiteHost _host;
    private readonly KoyWindowViewModel _vm;
    private readonly List<KoyGraphiteExpander> _expanders = [];
    private readonly List<KoyGraphitePageTop> _tops = [];
    private readonly HashSet<KoyGraphiteExpander> _openedByFilter = [];
    private KoyGraphiteSidebar? _sidebar;
    private KoyGraphiteSearchView? _search;
    private KoyGraphiteExpander? _advancedList;
    private readonly Dictionary<int, KoyGraphiteExpander> _secondary = [];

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

    public KoyGraphiteSidebar? Sidebar => _sidebar;

    public void Apply()
    {
        var root = (FrameworkElement)_host.Window.Content;
        KoyGraphiteLook.SetIsGraphite(root, true);

        KoyGraphiteResources.Apply(_host.Window);
        ThemeManager.Applied += OnThemeApplied;

        ApplyShell();
        ApplyPages();
        ApplySearch();

        OnPageChanged(_vm.SelectedPageIndex, _vm.SelectedPageIndex);
    }

    // ---- Kabuk: kenar menüsü, sütun, başlık çubuğu ----

    private void ApplyShell()
    {
        // Kenar menüsü gövdenin ilk çocuğu olur (eski klasik kenar çubuğunun yeri): içerik ve alt uyarılar üstte çizilir.
        var sidebar = new KoyGraphiteSidebar();
        Grid.SetColumn(sidebar, 0);
        _host.BodyGrid.Children.Insert(0, sidebar);
        sidebar.NavigateRequested += Navigate;
        sidebar.SearchKeyDown += _host.SearchKeys;
        _sidebar = sidebar;

        _host.SidebarColumn.Width = new GridLength(KoyWindowGraphite.SidebarWidth);

        // Marka kenar menüsüne geçer; başlık çubuğu içerikle aynı ada tonunda.
        _host.TitleBrand.Visibility = Visibility.Collapsed;
        _host.TitleBar.SetResourceReference(Border.BackgroundProperty, "KoyBgWindow");

        // Yarı saydam KoyBgWindow çift boyanıp "Varsayılana döndür" butonunun köşelerinde dikdörtgen izi bırakmasın.
        if (_host.Window.FindName("ResetPageHost") is Panel resetHost)
            resetHost.Background = Brushes.Transparent;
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

            var index = i;
            if (grid is not null)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(page, index);
            }

            if (RootPanel(page) is not { } panel)
                continue;

            ApplyTitle(index, panel);
            if (KoyWindowGraphite.MovesSubTabsToAdvanced(index))
                ApplyTopics(panel);
            if (index == KoyWindowPageIndex.Performance)
                WrapSection(panel, index, "NavPerformance", "IconGauge");
            if (index == KoyWindowPageIndex.Dictation)
                WrapSection(panel, index, "NavDictation", "IconMic");
            if (index == KoyWindowPageIndex.Extensions)
                WrapSection(panel, index, "NavExtensions", "IconPackage");
            if (index == KoyWindowPageIndex.Displays)
                ApplyDisplaysWallpaper(page);
            if (index == KoyWindowPageIndex.Shortcuts)
                ApplyShortcutsAdvanced(page, panel);
            if (index == KoyWindowGraphite.PrimaryIndex(KoyWindowGraphite.PageOf(index)) && KoyWindowGraphite.HasLivePreview(KoyWindowGraphite.PageOf(index)))
                ApplyTop(index, panel);
        }

        ApplyAdvancedList();
    }

    private static void ApplyTitle(int index, Panel panel)
    {
        var titleStyle = Application.Current?.TryFindResource("PageTitleStyle") as Style;
        if (panel.Children.OfType<TextBlock>().FirstOrDefault(t => t.Style == titleStyle && titleStyle is not null) is not { } title)
            return;

        var page = KoyWindowGraphite.PageOf(index);
        if (index == KoyWindowGraphite.PrimaryIndex(page))
        {
            // Sayfanın asıl bölümünün başlığı 0.3 sayfasının adı olur (Ekranlar → Ekranlar ve kısayollar).
            title.SetBinding(TextBlock.TextProperty, new Binding($"[{NavKey(page)}]") { Source = Loc.Instance });
            return;
        }

        // Gelişmiş listesinin başlığı ve alt başlığı açılır bölümün başlığında zaten yazıyor.
        if (index == KoyWindowPageIndex.Advanced)
        {
            var subtitleStyle = Application.Current?.TryFindResource("PageSubtitleStyle") as Style;
            var hidden = panel.Children.OfType<TextBlock>().Where(t => t == title || t.Style == subtitleStyle && subtitleStyle is not null).ToList();
            foreach (var t in hidden)
                t.Visibility = Visibility.Collapsed;
            return;
        }

        // Ek bölümün (Performans, Eklentiler, Kısayollar, Dikte) başlığı bölüm başlığına iner.
        title.Style = SectionTitleStyle(title.Style);
    }

    private void WrapSection(Panel panel, int index, string key, string icon)
    {
        var items = panel.Children.Cast<UIElement>().ToArray();
        panel.Children.Clear();
        var body = Topic(panel, key, icon);
        var topic = _expanders[^1];
        _secondary.Add(index, topic);
        // Başlık zaten düğmede. Bellek açıklaması ilk satırda da yer alıyor.
        foreach (var item in items.Skip(index == KoyWindowPageIndex.Performance ? 2 : 1))
            body.Children.Add(item);

        if (index == KoyWindowPageIndex.Extensions)
        {
            // Yalnız görünür mağaza dizin ve önizleme ister. Arama da mağazayı örter.
            body.IsVisibleChanged += (_, _) => _vm.Extensions.SetActive(body.IsVisible && _host.Window.IsVisible);
            topic.BodyShownChanged += () =>
            {
                if (!topic.IsBodyShown && _vm.SelectedPageIndex == index)
                    _vm.SelectPage(KoyWindowPageIndex.Appearance);
            };
        }
    }

    private StackPanel Topic(Panel panel, string key, string icon)
    {
        var expander = new KoyGraphiteExpander(() => "", key, icon);
        panel.Children.Add(expander);
        _expanders.Add(expander);
        return expander.CreateInnerBody();
    }

    // Alt sayfalar kendi ad kapsamlarını ve bağlarını korur. Arama da aynı denetimleri kullanır.
    private void ApplyTopics(Panel panel)
    {
        var topics = panel.Children.OfType<UserControl>().Where(c => c.Name.StartsWith("SubTab", StringComparison.Ordinal)).ToArray();
        foreach (var topic in topics)
            panel.Children.Remove(topic);

        foreach (var topic in topics)
        {
            var key = (string)topic.Tag;
            var icon = key switch
            {
                "SubTabGeneralSystem" => "IconRefreshCw",
                "SubTabGeneralProfiles" => "IconLayers",
                "SubTabGeneralRules" => "IconAppWindow",
                "SubTabNotchBehavior" => "IconBell",
                "SubTabNotchVisuals" => "IconPalette",
                "SubTabNotchPanels" => "IconLayers",
                "SubTabNotchSearch" => "IconSearch",
                "SubTabDockBehavior" => "IconAppWindow",
                "SubTabDockAppearance" => "IconPalette",
                "SubTabDockSections" => "IconLayers",
                "SubTabAppearanceTheme" => "IconPalette",
                _ => "IconActivity"
            };
            if (key == "SubTabGeneralSystem" && RootPanel(topic) is { } system)
            {
                foreach (var name in new[] { "RunAtStartupRow", "InterfaceLanguageRow", "HideWindowsTaskbarRow" })
                {
                    var row = (UIElement)topic.FindName(name);
                    system.Children.Remove(row);
                    panel.Children.Add(row);
                }
            }
            Topic(panel, key, icon).Children.Add(topic);
            if (key == "SubTabNotchPanels" && RootPanel(topic) is { } panels)
            {
                // Hesaplar ve konum, panel sırasını düzenlerken araya girmez.
                ExtractTopic("WeatherHeader", "CalAccountsHeader", "IconCloudSun");
                ExtractTopic("CalAccountsHeader", "PomodoroHeader", "IconCalendar");
                ExtractTopic("PomodoroHeader", "NotchTabBarHeader", "IconTimer");

                void ExtractTopic(string start, string end, string glyph)
                {
                    var first = (FrameworkElement)topic.FindName(start);
                    var last = (FrameworkElement)topic.FindName(end);
                    var body = Topic(panel, start, glyph);
                    var items = panels.Children.Cast<UIElement>().SkipWhile(e => e != first).TakeWhile(e => e != last).ToArray();
                    first.Visibility = Visibility.Collapsed;
                    foreach (var item in items)
                    {
                        panels.Children.Remove(item);
                        body.Children.Add(item);
                    }
                }
            }
        }
    }

    public void ApplyChangedOnly(bool only, Func<FrameworkElement, bool> hasChangedRow)
    {
        foreach (var topic in _expanders)
            topic.Visibility = only && !hasChangedRow(topic) ? Visibility.Collapsed : Visibility.Visible;
        foreach (var top in _tops)
            top.Children[0].Visibility = only ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ApplyShortcutsAdvanced(FrameworkElement page, Panel panel)
    {
        if (page.FindName("MouseHeader") is not UIElement header || panel.Children.IndexOf(header) is var at && at < 0)
            return;

        var moved = panel.Children.Cast<UIElement>().Skip(at).ToList();
        foreach (var element in moved)
            panel.Children.Remove(element);

        var expander = new KoyGraphiteExpander(() => "", "MouseAndCorners", "IconMouse");
        var body = expander.CreateInnerBody();
        foreach (var element in moved)
            body.Children.Add(element);
        panel.Children.Insert(at, expander);
        _expanders.Add(expander);
    }

    private static void ApplyDisplaysWallpaper(FrameworkElement page)
    {
        if (page.FindName("SchemaItems") is not FrameworkElement schema || schema.Parent is not Border border)
            return;

        border.CornerRadius = new CornerRadius(16);
        border.Background = GraphiteShapes.WarmWallpaper;
        border.BorderBrush = KoyGraphiteResources.Solid("#1FFFFFFF");
    }

    private void ApplyTop(int index, Panel panel)
    {
        KoyGraphitePageTop top = index switch
        {
            KoyWindowPageIndex.Notch => new NotchPageTop(_vm),
            KoyWindowPageIndex.Dock => new DockPageTop(_vm),
            _ => new AppearancePageTop(_vm),
        };

        var firstTopic = panel.Children.OfType<KoyGraphiteExpander>().First();
        panel.Children.Insert(panel.Children.IndexOf(firstTopic), top);
        _tops.Add(top);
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
    }

    // ---- Arama ----

    private void ApplySearch()
    {
        var search = new KoyGraphiteSearchView(_host.OpenResult, () => _vm.SettingsSearchQuery = "");
        Grid.SetColumn(search, 1);
        _host.BodyGrid.Children.Add(search);
        _search = search;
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
        for (DependencyObject? node = row.Element; node != null; node = LogicalTreeHelper.GetParent(node))
            if (node is KoyGraphiteExpander topic)
                return Strings.Get(NavKey(KoyWindowGraphite.PageOf(row.PageIndex))) + " › " + Strings.Get(topic.TitleKey);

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

    public void RevealSubTabs(int classicIndex, string? anchor = null)
    {
        var index = classicIndex switch
        {
            KoyWindowPageIndex.General => _vm.GeneralSubTabIndex,
            KoyWindowPageIndex.Notch => _vm.NotchSubTabIndex,
            KoyWindowPageIndex.Dock => _vm.DockSubTabIndex,
            KoyWindowPageIndex.Appearance => _vm.AppearanceSubTabIndex,
            _ => -1
        };
        if (index < 0 || _host.PagesHost.Children[classicIndex] is not FrameworkElement page ||
            page.FindName($"SubTab{index}") is not FrameworkElement topic)
            return;

        _vm.ShowChangedOnly = false;
        var target = anchor is null ? topic : topic.FindName(anchor) as FrameworkElement ?? topic;
        Reveal(target);
        var destination = target.Visibility == Visibility.Collapsed ? (FrameworkElement)target.Parent : target;
        _host.Window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            destination.BringIntoView(new Rect(0, 0, 1, 1)));
    }

    // ---- Durum ----

    /// <summary>Sayfa değişince: menü işareti, bölüm görünürlüğü; Genel'de bellek göstergesi tazelenir, ek bölüme gidildiyse oraya kaydırılır.</summary>
    public void OnPageChanged(int previous, int current)
    {
        _sidebar?.Select(Page);
        UpdateSections();
        if (_secondary.TryGetValue(current, out var topic))
        {
            if (current == KoyWindowPageIndex.Extensions)
                _vm.ShowChangedOnly = false;
            topic.Expand(animate: false);
        }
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

    /// <summary>"Yalnız değişenler" açıkken ayar konuları açılır; kapanınca o yüzden açılanlar kapanır.</summary>
    public void OnShowChangedOnly(bool on)
    {
        if (on)
        {
            foreach (var expander in _expanders.Where(e => !e.IsExpanded && e.TitleKey != "NavExtensions"))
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
        _vm.SettingsSearchQuery = "";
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
}
