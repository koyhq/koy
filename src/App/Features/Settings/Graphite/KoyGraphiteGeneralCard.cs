using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using Koy.App.Resources;

namespace Koy.App.Features.Settings.Graphite;

/// <summary>
/// 0.3 Genel sayfasının üstündeki bellek + sürüm karosu (tasarım: <c>KoyGenel.dc.html</c>).
/// Sol yarı <see cref="KoyWindowViewModel.MemoryUsageText"/> / <see cref="KoyWindowViewModel.MemoryPct"/> (Core:
/// <c>MemoryGauge</c>) ve boşta işlemci notunu, sağ yarı sürüm numarası, son denetim metni ve "Şimdi denetle" düğmesini
/// gösterir. Yalnız Grafit bayrağı açıkken kurulur.
/// </summary>
public sealed class KoyGraphiteGeneralCard : Border
{
    public KoyGraphiteGeneralCard(KoyWindowViewModel vm)
    {
        DataContext = vm;
        SetResourceReference(BackgroundProperty, "KoyGraphiteTile");
        SetResourceReference(BorderBrushProperty, "KoyBorderHairline");
        SetResourceReference(CornerRadiusProperty, "KoyRadiusRow");
        BorderThickness = new Thickness(1);
        Padding = new Thickness(16, 14, 16, 14);
        Margin = new Thickness(0, 8, 0, 10);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

        var left = BuildMemorySide();
        Grid.SetColumn(left, 0);
        grid.Children.Add(left);

        var right = BuildVersionSide(vm);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);

        Child = grid;
    }

    private static StackPanel BuildMemorySide()
    {
        var label = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold };
        label.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextSecondary");
        label.SetBinding(TextBlock.TextProperty, new Binding("[MemoryUsageTitle]") { Source = Loc.Instance });

        var value = new TextBlock { FontSize = 13, FontWeight = FontWeights.Bold, Style = LevelTextStyle() };
        value.SetBinding(TextBlock.TextProperty, new Binding(nameof(KoyWindowViewModel.MemoryUsageText)));
        DockPanel.SetDock(value, System.Windows.Controls.Dock.Right);

        var top = new DockPanel();
        top.Children.Add(value);
        top.Children.Add(label);

        var bar = new ProgressBar
        {
            Height = 6,
            Maximum = 100,
            Margin = new Thickness(0, 7, 0, 7),
            Style = MemoryBarStyle(),
        };
        bar.SetBinding(ProgressBar.ValueProperty, new Binding(nameof(KoyWindowViewModel.MemoryPct)));
        AutomationProperties.SetName(bar, Strings.Get("MemoryUsageTitle"));

        var summary = new TextBlock { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
        summary.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextSecondary");
        summary.SetBinding(TextBlock.TextProperty, new Binding("[GraphiteMemorySummary]") { Source = Loc.Instance });

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(top);
        stack.Children.Add(bar);
        stack.Children.Add(summary);
        return stack;
    }

    private static Border BuildVersionSide(KoyWindowViewModel vm)
    {
        var check = new Button { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        check.SetResourceReference(StyleProperty, "SettingButtonStyle");
        check.SetBinding(ContentControl.ContentProperty, new Binding(nameof(KoyWindowViewModel.CheckButtonText)));
        check.SetBinding(Button.CommandProperty, new Binding(nameof(KoyWindowViewModel.CheckUpdatesCommand)));
        DockPanel.SetDock(check, System.Windows.Controls.Dock.Right);

        var version = new TextBlock { Text = $"Koy {vm.AppVersion}", FontSize = 12.5, FontWeight = FontWeights.SemiBold };
        version.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextPrimary");

        var status = new TextBlock { FontSize = 11, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        status.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextSecondary");
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(KoyWindowViewModel.LastCheckText)));

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(version);
        info.Children.Add(status);

        var dock = new DockPanel();
        dock.Children.Add(check);
        dock.Children.Add(info);

        var side = new Border
        {
            Margin = new Thickness(16, 0, 0, 0),
            Padding = new Thickness(16, 0, 0, 0),
            BorderThickness = new Thickness(1, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = dock,
        };
        side.SetResourceReference(BorderBrushProperty, "KoyBorderHairline");
        return side;
    }

    private static Style LevelTextStyle()
    {
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("KoyStatusOk")));
        style.Triggers.Add(LevelTrigger(1, TextBlock.ForegroundProperty, "KoyStatusWarn"));
        style.Triggers.Add(LevelTrigger(2, TextBlock.ForegroundProperty, "KoyDangerText"));
        style.Seal();
        return style;
    }

    private static Style MemoryBarStyle()
    {
        var template = new ControlTemplate(typeof(ProgressBar));
        var grid = new FrameworkElementFactory(typeof(Grid));
        var track = new FrameworkElementFactory(typeof(Border), "PART_Track");
        track.SetValue(CornerRadiusProperty, new CornerRadius(3));
        track.SetResourceReference(BackgroundProperty, "KoyGraphiteWell");
        var indicator = new FrameworkElementFactory(typeof(Border), "PART_Indicator");
        indicator.SetValue(CornerRadiusProperty, new CornerRadius(3));
        indicator.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Left);
        indicator.SetValue(BackgroundProperty, new TemplateBindingExtension(Control.ForegroundProperty));
        grid.AppendChild(track);
        grid.AppendChild(indicator);
        template.VisualTree = grid;

        var style = new Style(typeof(ProgressBar));
        style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("KoyStatusOk")));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        style.Triggers.Add(LevelTrigger(1, Control.ForegroundProperty, "KoyStatusWarn"));
        style.Triggers.Add(LevelTrigger(2, Control.ForegroundProperty, "KoyDangerText"));
        style.Seal();
        return style;
    }

    private static DataTrigger LevelTrigger(int level, DependencyProperty property, string brushKey)
    {
        var trigger = new DataTrigger { Binding = new Binding(nameof(KoyWindowViewModel.MemoryLevel)), Value = level };
        trigger.Setters.Add(new Setter(property, new DynamicResourceExtension(brushKey)));
        return trigger;
    }
}
