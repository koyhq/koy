using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using Koy.App.Resources;
using Koy.Core.Appearance;

namespace Koy.App.Features.Settings.Graphite;

/// <summary>
/// 0.3 Görünüm sayfasında küçük resimli kartların altındaki vurgu rengi + hareket hızı karosu
/// (tasarım: <c>KoyGorunum.dc.html</c>). Aynı ayarların tam satırları Gelişmiş bölümünde kalır.
/// </summary>
public sealed class KoyGraphiteAppearanceCard : Border
{
    private static readonly (string Hex, string Key)[] Accents =
    [
        ("#3B82F6", "AccentBlue"),
        ("#8B5CF6", "AccentPurple"),
        ("#EC4899", "AccentPink"),
        ("#F97316", "AccentOrange"),
        ("#22C55E", "AccentGreen"),
        ("#14B8A6", "AccentTeal"),
    ];

    private static readonly (AnimationSpeed Speed, string Key)[] Speeds =
    [
        (AnimationSpeed.Calm, "AnimGentle"),
        (AnimationSpeed.Normal, "AnimNormal"),
        (AnimationSpeed.Fast, "AnimFast"),
        (AnimationSpeed.Off, "AnimOff"),
    ];

    public KoyGraphiteAppearanceCard(KoyWindowViewModel vm, Action<string?> onAccentHover)
    {
        DataContext = vm;
        SetResourceReference(BackgroundProperty, "KoyGraphiteTile");
        SetResourceReference(BorderBrushProperty, "KoyBorderHairline");
        SetResourceReference(CornerRadiusProperty, "KoyRadiusRow");
        BorderThickness = new Thickness(1);
        Margin = new Thickness(0, 0, 0, 8);

        var divider = new Border { Height = 1 };
        divider.SetResourceReference(BackgroundProperty, "KoyBorderHairline");

        var stack = new StackPanel();
        stack.Children.Add(BuildAccentRow(onAccentHover));
        stack.Children.Add(divider);
        stack.Children.Add(BuildSpeedRow());
        Child = stack;
    }

    private static Grid BuildAccentRow(Action<string?> onAccentHover)
    {
        var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        dots.SetBinding(IsEnabledProperty, new Binding(nameof(KoyWindowViewModel.UseWindowsAccent)) { Converter = InverseBooleanConverter.Instance });
        var disabledStyle = new Style(typeof(StackPanel));
        var disabledTrigger = new Trigger { Property = IsEnabledProperty, Value = false };
        disabledTrigger.Setters.Add(new Setter(OpacityProperty, 0.4));
        disabledStyle.Triggers.Add(disabledTrigger);
        disabledStyle.Seal();
        dots.Style = disabledStyle;

        foreach (var (hex, key) in Accents)
        {
            var dot = new RadioButton
            {
                GroupName = "GraphiteAccent",
                Background = KoyGraphiteResources.Solid(hex),
                ToolTip = Strings.Get(key),
            };
            dot.SetResourceReference(StyleProperty, "ColorRadioStyle");
            AutomationProperties.SetName(dot, Strings.Get(key));
            dot.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(KoyWindowViewModel.AccentColor))
            {
                Converter = ComparisonToBoolConverter.Instance,
                ConverterParameter = hex,
            });
            dot.MouseEnter += (_, _) => onAccentHover(hex);
            dot.MouseLeave += (_, _) => onAccentHover(null);
            dot.GotKeyboardFocus += (_, _) => onAccentHover(hex);
            dot.LostKeyboardFocus += (_, _) => onAccentHover(null);
            dots.Children.Add(dot);
        }

        return Row("AccentColorTitle", "GraphiteAccentDesc", dots);
    }

    private static Grid BuildSpeedRow()
    {
        var items = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (speed, key) in Speeds)
        {
            var radio = new RadioButton { GroupName = "GraphiteAnimSpeed" };
            radio.SetResourceReference(StyleProperty, "SegRadioStyle");
            radio.SetBinding(ContentControl.ContentProperty, new Binding($"[{key}]") { Source = Loc.Instance });
            radio.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(KoyWindowViewModel.AnimationSpeed))
            {
                Converter = ComparisonToBoolConverter.Instance,
                ConverterParameter = speed,
            });
            items.Children.Add(radio);
        }

        var seg = new Border { VerticalAlignment = VerticalAlignment.Center, Child = items };
        seg.SetResourceReference(StyleProperty, "SegmentContainerStyle");
        return Row("AnimationTitle", "GraphiteMotionSpeedDesc", seg);
    }

    private static Grid Row(string titleKey, string descKey, FrameworkElement control)
    {
        var title = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold };
        title.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextPrimary");
        title.SetBinding(TextBlock.TextProperty, new Binding($"[{titleKey}]") { Source = Loc.Instance });

        var desc = new TextBlock { FontSize = 11, Margin = new Thickness(0, 1, 0, 0), TextWrapping = TextWrapping.Wrap };
        desc.SetResourceReference(TextBlock.ForegroundProperty, "KoyTextSecondary");
        desc.SetBinding(TextBlock.TextProperty, new Binding($"[{descKey}]") { Source = Loc.Instance });

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        text.Children.Add(title);
        text.Children.Add(desc);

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
