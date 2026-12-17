using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Koy.App.Resources;

namespace Koy.App.Features.Settings.Graphite;

/// <summary>Arama sonucunun 0.3 görünümü: başlık, açıklama ve sayfa rozeti ("Çentik › Gelişmiş").</summary>
public sealed record GraphiteSearchHit(string Title, string Description, string Badge, SettingsSearchResult Result);

/// <summary>
/// Arama sonuçları içerik alanında (tasarımdaki "Arama sonuçları: …" görünümü): başlık, sonuç sayısı, "Sayfaya dön" ve
/// tek karoda satırlar; her satırın sağında bulunduğu sayfanın rozeti. Tıklayınca bugünkü yol (sayfayı aç, alt sekme,
/// kaydır, vurgula) çalışır; satır bir Gelişmiş bölümündeyse bölüm açılır.
/// </summary>
public sealed class KoyGraphiteSearchView : ScrollViewer
{
    private readonly TextBlock _title = new() { FontSize = 18, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _count = new() { Margin = new Thickness(0, 3, 0, 0) };
    private readonly StackPanel _rows = new();
    private readonly Border _tile;
    private readonly Action<SettingsSearchResult> _open;

    public KoyGraphiteSearchView(Action<SettingsSearchResult> open, Action back)
    {
        _open = open;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Padding = new Thickness(28, 24, 24, 24);
        Visibility = Visibility.Collapsed;

        _title.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextPrimary");
        _count.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextSecondary");
        _count.SetResourceReference(TextBlock.FontSizeProperty, "KoyFontCaption");

        var backButton = new Button { VerticalAlignment = VerticalAlignment.Center };
        backButton.SetResourceReference(StyleProperty, "SettingButtonStyle");
        backButton.SetBinding(ContentProperty, new System.Windows.Data.Binding("[GraphiteSearchBack]") { Source = Loc.Instance });
        backButton.Click += (_, _) => back();

        var header = new DockPanel { Margin = new Thickness(0, 0, 16, 14) };
        DockPanel.SetDock(backButton, System.Windows.Controls.Dock.Right);
        header.Children.Add(backButton);
        var titles = new StackPanel();
        titles.Children.Add(_title);
        titles.Children.Add(_count);
        header.Children.Add(titles);

        _tile = new Border { BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 16, 0), Child = _rows };
        _tile.SetResourceReference(Border.BackgroundProperty, "KoyGraphiteTile");
        _tile.SetResourceReference(Border.BorderBrushProperty, "KoyBorderHairline");
        _tile.SetResourceReference(Border.CornerRadiusProperty, "KoyRadiusRow");

        var stack = new StackPanel();
        stack.Children.Add(header);
        stack.Children.Add(_tile);
        Content = stack;
    }

    public void Show(string query, IReadOnlyList<GraphiteSearchHit> hits)
    {
        _title.Text = string.Format(CultureInfo.CurrentCulture, Strings.Get("GraphiteSearchTitle"), query.Trim());
        _count.Text = string.Format(CultureInfo.CurrentCulture, Strings.Get("GraphiteSearchCount"), hits.Count);
        _rows.Children.Clear();
        if (hits.Count == 0)
        {
            var none = new TextBlock { Text = Strings.Get("SettingsSearchNoResult"), Margin = new Thickness(14, 12, 14, 12) };
            none.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextSecondary");
            _rows.Children.Add(none);
        }

        for (var i = 0; i < hits.Count; i++)
            _rows.Children.Add(Row(hits[i], first: i == 0));
        ScrollToTop();
    }

    private Button Row(GraphiteSearchHit hit, bool first)
    {
        var title = new TextBlock { Text = hit.Title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        title.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextPrimary");
        title.SetResourceReference(TextBlock.FontSizeProperty, "KoyFontRowTitle");
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(title);
        if (hit.Description.Length > 0)
        {
            var desc = new TextBlock { Text = hit.Description, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            desc.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextSecondary");
            desc.SetResourceReference(TextBlock.FontSizeProperty, "KoyFontCaption");
            texts.Children.Add(desc);
        }

        var badgeText = new TextBlock { Text = hit.Badge, MaxWidth = 160, TextWrapping = TextWrapping.Wrap, FontSize = 12, FontWeight = FontWeights.SemiBold };
        badgeText.SetResourceReference(TextBlock.ForegroundProperty, "KoyAccentText");
        var badge = new Border { Padding = new Thickness(10, 4, 10, 4), CornerRadius = new CornerRadius(10), Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = badgeText };
        badge.SetResourceReference(Border.BackgroundProperty, "KoyGraphiteRaised");

        var row = new DockPanel();
        DockPanel.SetDock(badge, System.Windows.Controls.Dock.Right);
        row.Children.Add(badge);
        row.Children.Add(texts);

        var button = new Button
        {
            Content = row,
            Cursor = Cursors.Hand,
            Template = RowTemplate(first),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        button.SetResourceReference(FocusVisualStyleProperty, "KoyFocusVisual");
        AutomationProperties.SetName(button, hit.Title + ", " + hit.Badge);
        button.Click += (_, _) => _open(hit.Result);
        return button;
    }

    // Satırlar arası 1 px çizgi (tasarımdaki .row+.row), üzerine gelince hafif ton.
    private static ControlTemplate RowTemplate(bool first)
    {
        var template = new ControlTemplate(typeof(Button));
        var bg = new FrameworkElementFactory(typeof(Border), "bg");
        bg.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        bg.SetValue(Border.PaddingProperty, new Thickness(14, 10, 14, 10));
        bg.SetValue(Border.BorderThicknessProperty, new Thickness(0, first ? 0 : 1, 0, 0));
        bg.SetResourceReference(Border.BorderBrushProperty, "KoyBorderShell");
        bg.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        template.VisualTree = bg;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("KoyBgHover"), "bg"));
        template.Triggers.Add(hover);
        return template;
    }
}
