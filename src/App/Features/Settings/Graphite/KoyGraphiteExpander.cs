using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Koy.App.Resources;
using Koy.Core.Appearance;

namespace Koy.App.Features.Settings.Graphite;

/// <summary>
/// Sayfanın açılır "Gelişmiş" bölümü (tasarımdaki <c>advbtn</c> + <c>advbody</c>): kabarık karo, başlık düğmesi ve gövde.
/// Gövde ya karonun içindedir (bugünkü alt sekmeler buraya taşınır) ya da dışarıdadır (Hakkında'nın altındaki
/// geliştirici kipi listesi, kendi sayfa öğesi). Açılış 240 ms, kapanış 180 ms; yükseklik, saydamlık, 8 DIP kayma ve
/// ok dönüşü tek kritik sönümlü yayla sürer. Gövde bir kez ölçülür, kare başına yalnız boyu değişir.
/// </summary>
public sealed class KoyGraphiteExpander : Border
{
    private readonly Button _header;
    private readonly TextBlock _summary;
    private readonly RotateTransform _chevron = new();
    private readonly GraphiteSpring _progress;
    private readonly Func<string> _summaryText;
    private FrameworkElement? _body;
    private TranslateTransform? _bodyShift;
    private double _naturalHeight;

    public string TitleKey { get; }

    public KoyGraphiteExpander(Func<string> summary, string titleKey = "NavAdvanced", string iconKey = "IconSettings")
    {
        TitleKey = titleKey;
        _summaryText = summary;
        SetResourceReference(BackgroundProperty, "KoyGraphiteTile");
        SetResourceReference(BorderBrushProperty, "KoyBorderHairline");
        SetResourceReference(CornerRadiusProperty, "KoyRadiusRow");
        BorderThickness = new Thickness(1);
        Margin = new Thickness(0, 4, 0, 4);

        var title = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        title.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextPrimary");
        title.SetResourceReference(TextBlock.FontSizeProperty, "KoyFontRowTitle");
        title.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding($"[{titleKey}]") { Source = Loc.Instance });

        _summary = new TextBlock { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        _summary.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextSecondary");
        _summary.SetResourceReference(TextBlock.FontSizeProperty, "KoyFontCaption");

        var icon = new KoyIcon { Size = 15, StrokeWidth = 2, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(KoyIcon.DataProperty, iconKey);
        icon.SetResourceReference(Control.ForegroundProperty, "KoyTextSecondary");

        var chevron = new KoyIcon { Size = 15, StrokeWidth = 2, RenderTransform = _chevron, RenderTransformOrigin = new Point(0.5, 0.5), VerticalAlignment = VerticalAlignment.Center };
        chevron.SetResourceReference(KoyIcon.DataProperty, "IconChevronDown");
        chevron.SetResourceReference(Control.ForegroundProperty, "KoyTextSecondary");

        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(chevron, System.Windows.Controls.Dock.Right);
        row.Children.Add(chevron);
        row.Children.Add(icon);
        if (titleKey == "NavAdvanced")
        {
            row.Children.Add(title);
            row.Children.Add(_summary);
        }
        else
        {
            title.TextWrapping = TextWrapping.Wrap;
            row.Children.Add(title);
        }

        _header = new Button
        {
            Content = row,
            Template = HeaderTemplate(),
            Cursor = Cursors.Hand,
            Padding = new Thickness(14, 12, 14, 12),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        _header.SetResourceReference(FocusVisualStyleProperty, "KoyFocusVisual");
        _header.Click += (_, _) => Toggle();
        _header.SetBinding(AutomationProperties.NameProperty, new System.Windows.Data.Binding($"[{titleKey}]") { Source = Loc.Instance });

        var stack = new StackPanel();
        stack.Children.Add(_header);
        Child = stack;

        _progress = new GraphiteSpring(0, KoyWindowGraphite.AdvancedOpenSeconds, ApplyProgress, OnSettled);
        RefreshText();
        Loc.Instance.PropertyChanged += OnLanguageChanged;
        Unloaded += (_, _) => Loc.Instance.PropertyChanged -= OnLanguageChanged;
        Loaded += (_, _) =>
        {
            Loc.Instance.PropertyChanged -= OnLanguageChanged;
            Loc.Instance.PropertyChanged += OnLanguageChanged;
        };
    }

    /// <summary>Açık mı (ya da açılıyor mu).</summary>
    public bool IsExpanded { get; private set; }

    /// <summary>Gövde şu an yer kaplıyor mu (açık ya da kapanırken). Dış gövdenin sayfa görünürlüğü buna bakar.</summary>
    public bool IsBodyShown => IsExpanded || _progress.IsMoving || _progress.Value > 0;

    /// <summary>Dış gövdenin görünürlüğü değişince (Hakkında › geliştirici listesi).</summary>
    public event Action? BodyShownChanged;

    /// <summary>Açılmadan hemen önce (gövde ölçülmeden): içeriği kurmak için.</summary>
    public event Action? Expanding;

    /// <summary>Karonun içindeki gövde paneli; taşınan öğeler buraya eklenir.</summary>
    public StackPanel CreateInnerBody()
    {
        var body = new StackPanel { Margin = new Thickness(12, 0, 12, 12), Visibility = Visibility.Collapsed };
        ((StackPanel)Child).Children.Add(body);
        AttachBody(body);
        return body;
    }

    /// <summary>Karonun dışındaki bir öğeyi gövde yapar (görünürlüğünü <see cref="BodyShownChanged"/> ile sahibi yönetir).</summary>
    public void AttachBody(FrameworkElement body)
    {
        _body = body;
        _bodyShift = new TranslateTransform();
        body.RenderTransform = _bodyShift;
    }

    /// <summary>Gövdeyi geri verir (bayrak kapanınca): eklenen dönüşüm ve boy kaldırılır.</summary>
    public void DetachBody()
    {
        if (_body is null)
            return;
        _progress.SnapTo(0);
        _body.ClearValue(RenderTransformProperty);
        _body.ClearValue(HeightProperty);
        _body.ClearValue(OpacityProperty);
        _body.ClearValue(ClipToBoundsProperty);
        _body = null;
        Loc.Instance.PropertyChanged -= OnLanguageChanged;
    }

    public void Toggle()
    {
        if (IsExpanded)
            Collapse(animate: true);
        else
            Expand(animate: true);
    }

    public void Expand(bool animate)
    {
        if (_body is null)
            return;
        var wasShown = IsBodyShown;
        Expanding?.Invoke();
        IsExpanded = true;
        UpdateStatus();
        _body.Visibility = Visibility.Visible;
        if (!animate || !IsLoaded)
        {
            _progress.SnapTo(1);
            Notify(wasShown);
            return;
        }

        MeasureBody();
        _body.ClipToBounds = true;
        _progress.AnimateTo(1, KoyWindowGraphite.AdvancedOpenSeconds);
        Notify(wasShown);
    }

    public void Collapse(bool animate)
    {
        if (_body is null)
            return;
        IsExpanded = false;
        UpdateStatus();
        if (!animate || !IsLoaded || _body.Visibility != Visibility.Visible)
        {
            _progress.SnapTo(0);
            return;
        }

        MeasureBody();
        _body.ClipToBounds = true;
        _progress.AnimateTo(0, KoyWindowGraphite.AdvancedCloseSeconds);
    }

    // Doğal boy bir kez ölçülür (sonsuz yükseklikle); kare başına yalnız Height değişir, çocukların ölçüsü önbellekte kalır.
    private void MeasureBody()
    {
        if (_body is null)
            return;
        var width = _body.ActualWidth > 0 ? _body.ActualWidth : Math.Max(0, ActualWidth - 26);
        _body.ClearValue(HeightProperty);
        _body.Measure(new Size(width > 0 ? width : double.PositiveInfinity, double.PositiveInfinity));
        _naturalHeight = _body.DesiredSize.Height;
    }

    private void ApplyProgress(double p)
    {
        _chevron.Angle = 180 * p;
        if (_body is null)
            return;
        var moving = _progress.IsMoving;
        _body.Opacity = p;
        if (_bodyShift is not null)
            _bodyShift.Y = -KoyWindowGraphite.AdvancedRise * (1 - p);
        if (moving)
            _body.Height = Math.Max(0, _naturalHeight * p);
    }

    private void OnSettled()
    {
        if (_body is null)
            return;
        _body.ClearValue(HeightProperty);
        _body.ClipToBounds = false;
        if (!IsExpanded)
        {
            _body.Visibility = Visibility.Collapsed;
            BodyShownChanged?.Invoke();
        }
    }

    private void Notify(bool wasShown)
    {
        if (wasShown != IsBodyShown || IsBodyShown)
            BodyShownChanged?.Invoke();
    }

    private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => RefreshText();

    private void UpdateStatus() =>
        AutomationProperties.SetItemStatus(_header, Strings.Get(IsExpanded ? "TopicExpanded" : "TopicCollapsed"));

    private void RefreshText()
    {
        UpdateStatus();
        var text = _summaryText();
        _summary.Text = string.IsNullOrEmpty(text) ? "" : "· " + text;
    }

    /// <summary>Öğenin üstündeki bütün Gelişmiş bölümlerini animasyonsuz açar (arama sonucuna gidilirken).</summary>
    public static void RevealAncestors(DependencyObject element, IEnumerable<KoyGraphiteExpander> all)
    {
        foreach (var expander in all)
        {
            if (expander._body is { } body && (body == element || IsDescendant(body, element)))
                expander.Expand(animate: false);
        }
    }

    /// <summary>Öğe bir Gelişmiş bölümünün gövdesi mi (kapalıyken gizli; arama sonucu onu açar, satır erişilebilir sayılır).</summary>
    public static bool IsBody(DependencyObject element, IEnumerable<KoyGraphiteExpander> all) =>
        all.Any(e => ReferenceEquals(e._body, element));

    /// <summary>Öğe bir Gelişmiş bölümünün içinde mi (arama rozeti için).</summary>
    public static bool IsInside(DependencyObject element, IEnumerable<KoyGraphiteExpander> all) =>
        all.Any(e => e._body is { } body && body is not UserControl && IsDescendant(body, element));

    private static bool IsDescendant(DependencyObject ancestor, DependencyObject element)
    {
        for (DependencyObject? current = element; current is not null; current = LogicalTreeHelper.GetParent(current))
        {
            if (current == ancestor)
                return true;
        }

        return false;
    }

    private static ControlTemplate HeaderTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var bg = new FrameworkElementFactory(typeof(Border), "bg");
        bg.SetValue(BackgroundProperty, Brushes.Transparent);
        bg.SetValue(PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        bg.SetResourceReference(CornerRadiusProperty, "KoyRadiusRow");
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        bg.AppendChild(content);
        template.VisualTree = bg;

        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension("KoyBgHover"), "bg"));
        template.Triggers.Add(hover);
        return template;
    }
}
