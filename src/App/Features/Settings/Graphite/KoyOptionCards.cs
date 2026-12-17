using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Koy.App.Resources;

namespace Koy.App.Features.Settings.Graphite;

/// <summary>Küçük resimli seçenek kartı: ayar değeri, Loc anahtarı ve küçük resmi üreten işlev.</summary>
public sealed record OptionCardItem(object Value, string LabelKey, Func<FrameworkElement> Thumbnail);

/// <summary>
/// Görsel bir ayarın küçük resimli seçenek kartları (tasarımdaki <c>optcard</c> ızgarası): kabarık karo, başlık ve eşit
/// sütunlu kartlar. Seçim ViewModel'e yazılır; üzerine gelinen (ya da klavyeyle odaklanan) kart <see cref="Hovered"/>
/// olur ve canlı önizleme seçim yapılmadan onu gösterir.
/// </summary>
public sealed class KoyOptionCardGroup : Border
{
    private readonly List<(OptionCardItem Item, RadioButton Card)> _cards = [];
    private readonly Func<object?> _getSelected;
    private readonly Action<object> _setSelected;
    private bool _syncing;

    public string TitleKey { get; }
    public string PropertyName { get; }
    public IReadOnlyList<string> Labels => _cards.Select(c => Strings.Get(c.Item.LabelKey)).ToArray();

    public KoyOptionCardGroup(string titleKey, string propertyName, IReadOnlyList<OptionCardItem> items, Func<object?> getSelected, Action<object> setSelected, int? columns = null)
    {
        TitleKey = titleKey;
        PropertyName = propertyName;
        _getSelected = getSelected;
        _setSelected = setSelected;
        SetResourceReference(BackgroundProperty, "KoyGraphiteTile");
        var style = new Style(typeof(KoyOptionCardGroup));
        style.Setters.Add(new Setter(BorderBrushProperty, new DynamicResourceExtension("KoyBorderHairline")));
        var highlight = new Trigger { Property = SettingsRowState.IsHighlightedProperty, Value = true };
        highlight.Setters.Add(new Setter(BorderBrushProperty, new DynamicResourceExtension("KoyAccent")));
        style.Triggers.Add(highlight);
        var filter = new Trigger { Property = SettingsRowState.IsFilteredOutProperty, Value = true };
        filter.Setters.Add(new Setter(VisibilityProperty, Visibility.Collapsed));
        style.Triggers.Add(filter);
        Style = style;
        SetResourceReference(CornerRadiusProperty, "KoyRadiusRow");
        BorderThickness = new Thickness(1);
        Padding = new Thickness(12, 10, 12, 12);
        Margin = new Thickness(0, 0, 0, 8);

        var title = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextSecondary");
        title.SetResourceReference(TextBlock.FontSizeProperty, "KoyFontCaption");
        title.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding($"[{titleKey}]") { Source = Loc.Instance });

        var grid = new UniformGrid { Columns = columns ?? items.Count, Rows = 1, Margin = new Thickness(-3, 0, -3, 0) };
        var group = "koy-graphite-" + titleKey;
        foreach (var item in items)
        {
            var card = MakeCard(item, group);
            _cards.Add((item, card));
            grid.Children.Add(card);
        }

        var stack = new StackPanel();
        stack.Children.Add(title);
        stack.Children.Add(grid);
        Child = stack;
        RefreshSelection();
    }

    /// <summary>Üzerine gelinen kartın değeri; yoksa null.</summary>
    public object? Hovered { get; private set; }

    /// <summary>Üzerine gelinen kart değişince (önizleme yenilenir).</summary>
    public event Action? HoverChanged;

    /// <summary>ViewModel değişince işaretli kartı eşitler (döngüye girmeden).</summary>
    public void RefreshSelection()
    {
        _syncing = true;
        var selected = _getSelected();
        foreach (var (item, card) in _cards)
            card.IsChecked = Equals(item.Value, selected);
        _syncing = false;
    }

    /// <summary>Anlık görüntü ve ölçüm için: üzerine gelinmiş gibi göster.</summary>
    public void SimulateHover(object? value) => SetHovered(value);

    private RadioButton MakeCard(OptionCardItem item, string group)
    {
        var label = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 7, 0, 0), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        label.SetResourceReference(TextBlock.FontSizeProperty, "KoyFontCaption");
        label.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding($"[{item.LabelKey}]") { Source = Loc.Instance });

        var thumbHost = new Border { Height = 34, CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = item.Thumbnail() };
        thumbHost.SetResourceReference(BackgroundProperty, "KoyGraphiteWell");

        var content = new StackPanel();
        content.Children.Add(thumbHost);
        content.Children.Add(label);

        var card = new RadioButton
        {
            GroupName = group,
            Content = content,
            Template = CardTemplate(),
            Cursor = Cursors.Hand,
            Margin = new Thickness(3, 0, 3, 0),
            Padding = new Thickness(5),
            Tag = item.Value,
        };
        card.SetResourceReference(Control.ForegroundProperty, "KoyTextPrimary");
        card.SetResourceReference(FocusVisualStyleProperty, "KoyFocusVisual");
        card.SetBinding(AutomationProperties.NameProperty, new System.Windows.Data.Binding($"[{item.LabelKey}]") { Source = Loc.Instance });
        card.Checked += (_, _) =>
        {
            if (!_syncing)
                _setSelected(item.Value);
        };
        card.MouseEnter += (_, _) => SetHovered(item.Value);
        card.MouseLeave += (_, _) => ClearHovered(item.Value);
        card.GotKeyboardFocus += (_, _) => SetHovered(item.Value);
        card.LostKeyboardFocus += (_, _) => ClearHovered(item.Value);
        return card;
    }

    private void SetHovered(object? value)
    {
        if (Equals(Hovered, value))
            return;
        Hovered = value;
        HoverChanged?.Invoke();
    }

    private void ClearHovered(object value)
    {
        if (Equals(Hovered, value))
            SetHovered(null);
    }

    // Seçili kart kabarık (#2A2729 + vurgu çerçeve), üzerine gelince hafif ton; kart zemini saydam.
    private static ControlTemplate CardTemplate()
    {
        var template = new ControlTemplate(typeof(RadioButton));
        var bg = new FrameworkElementFactory(typeof(Border), "bg");
        bg.SetValue(BackgroundProperty, Brushes.Transparent);
        bg.SetValue(BorderBrushProperty, Brushes.Transparent);
        bg.SetValue(BorderThicknessProperty, new Thickness(1.5));
        bg.SetValue(PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        bg.SetResourceReference(CornerRadiusProperty, "KoyRadiusControl");
        bg.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        template.VisualTree = bg;

        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension("KoyBgHover"), "bg"));
        template.Triggers.Add(hover);

        var check = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        check.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension("KoyGraphiteRaised"), "bg"));
        check.Setters.Add(new Setter(BorderBrushProperty, new DynamicResourceExtension("KoyAccent"), "bg"));
        template.Triggers.Add(check);
        return template;
    }
}
