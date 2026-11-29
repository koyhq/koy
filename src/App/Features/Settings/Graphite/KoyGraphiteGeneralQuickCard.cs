using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Koy.App.Features.ControlCenter;
using Koy.App.Resources;
using Koy.Core.Settings;

namespace Koy.App.Features.Settings.Graphite;

/// <summary>
/// 0.3 Genel sayfasındaki günlük ayar karoları (tasarım: <c>KoyGenel.dc.html</c> satır 147–189):
/// Windows açılınca başlat, görev çubuğunu gizle, arayüz dili, otomatik güncelleme ve güncelleme kanalı.
/// Yalnız Grafit bayrağı açıkken eklenir; kapatılınca kaldırılır.
/// </summary>
public sealed class KoyGraphiteGeneralQuickCard : StackPanel
{
    public KoyGraphiteGeneralQuickCard(KoyWindowViewModel vm)
    {
        DataContext = vm;

        var startup = ToggleRow("RunAtStartupTitle", null, nameof(KoyWindowViewModel.RunAtStartup));
        var taskbar = ToggleRow("HideWindowsTaskbarTitle", "HideWindowsTaskbarDesc", nameof(KoyWindowViewModel.HideWindowsTaskbar),
            enabledPath: nameof(KoyWindowViewModel.DockIsFullWidth), invertEnabled: true);
        var lang = Row("InterfaceLanguageTitle", null, LanguageSegment());
        Children.Add(Tile(new Thickness(0, 0, 0, 8), startup, taskbar, lang));

        var updates = Row("AutoCheckUpdatesTitle", null, UpdatesControls());
        Children.Add(Tile(new Thickness(0, 0, 0, 10), updates));
    }

    private static Border Tile(Thickness margin, params UIElement[] rows)
    {
        var stack = new StackPanel();
        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0)
            {
                var divider = new Border { Height = 1 };
                divider.SetResourceReference(Border.BackgroundProperty, "KoyBorderHairline");
                stack.Children.Add(divider);
            }
            stack.Children.Add(rows[i]);
        }

        var border = new Border { BorderThickness = new Thickness(1), Margin = margin, Child = stack };
        border.SetResourceReference(Border.BackgroundProperty, "KoyGraphiteTile");
        border.SetResourceReference(Border.BorderBrushProperty, "KoyBorderHairline");
        border.SetResourceReference(Border.CornerRadiusProperty, "KoyRadiusRow");
        return border;
    }

    private static Grid ToggleRow(string titleKey, string? descKey, string checkedPath, string? enabledPath = null, bool invertEnabled = false)
    {
        var toggle = new CheckBox { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        toggle.SetResourceReference(StyleProperty, "ToggleSwitchStyle");
        AutomationProperties.SetName(toggle, Strings.Get(titleKey));
        toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding(checkedPath));
        if (enabledPath is not null)
        {
            toggle.SetBinding(IsEnabledProperty, new Binding(enabledPath)
            {
                Converter = invertEnabled ? InverseBoolConverter.Instance : null,
            });
        }

        return Row(titleKey, descKey, toggle);
    }

    private static Border LanguageSegment()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(SegmentOption("Türkçe (TR)", null, "GraphiteLang", nameof(KoyWindowViewModel.Language), "tr"));
        panel.Children.Add(SegmentOption("English (EN)", null, "GraphiteLang", nameof(KoyWindowViewModel.Language), "en"));

        var seg = new Border { VerticalAlignment = VerticalAlignment.Center, Child = panel };
        seg.SetResourceReference(StyleProperty, "SegmentContainerStyle");
        return seg;
    }

    private static StackPanel UpdatesControls()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(SegmentOption(null, "ChannelStable", "GraphiteUpdateChan", nameof(KoyWindowViewModel.UpdateChannel), UpdateChannel.Stable));
        panel.Children.Add(SegmentOption(null, "ChannelPreview", "GraphiteUpdateChan", nameof(KoyWindowViewModel.UpdateChannel), UpdateChannel.Preview));

        var seg = new Border { VerticalAlignment = VerticalAlignment.Center, Child = panel };
        seg.SetResourceReference(StyleProperty, "SegmentContainerStyle");

        var toggle = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        toggle.SetResourceReference(StyleProperty, "ToggleSwitchStyle");
        AutomationProperties.SetName(toggle, Strings.Get("AutoCheckUpdatesTitle"));
        toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(KoyWindowViewModel.AutoCheckUpdates)));

        var host = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        host.Children.Add(seg);
        host.Children.Add(toggle);
        return host;
    }

    private static RadioButton SegmentOption(string? literal, string? key, string group, string path, object value)
    {
        var radio = new RadioButton { GroupName = group };
        radio.SetResourceReference(StyleProperty, "SegRadioStyle");
        if (key is not null)
            radio.SetBinding(ContentControl.ContentProperty, new Binding($"[{key}]") { Source = Loc.Instance });
        else
            radio.Content = literal;

        radio.SetBinding(ToggleButton.IsCheckedProperty, new Binding(path)
        {
            Converter = ComparisonToBoolConverter.Instance,
            ConverterParameter = value,
        });
        return radio;
    }

    private static Grid Row(string titleKey, string? descKey, FrameworkElement control)
    {
        var title = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold };
        title.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextPrimary");
        title.SetBinding(TextBlock.TextProperty, new Binding($"[{titleKey}]") { Source = Loc.Instance });

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        text.Children.Add(title);
        if (descKey is not null)
        {
            var desc = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
            desc.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextSecondary");
            desc.SetBinding(TextBlock.TextProperty, new Binding($"[{descKey}]") { Source = Loc.Instance });
            text.Children.Add(desc);
        }

        var grid = new Grid { Margin = new Thickness(14, 11, 14, 11) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(text, 0);
        Grid.SetColumn(control, 1);
        grid.Children.Add(text);
        grid.Children.Add(control);
        return grid;
    }
}
