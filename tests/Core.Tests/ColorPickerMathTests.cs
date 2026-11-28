using Koy.Core.Clipboard;
using Koy.Core.ColorPicker;
using Koy.Core.Display;
using Koy.Core.Shell;
using Koy.Core.Shortcuts;

namespace Koy.Core.Tests;

public class ColorPickerMathTests
{
    private static DisplayMonitor Monitor(int left, int top, int w, int h, double scale = 1.0) =>
        new("m", "m", new WindowRect(left, top, left + w, top + h), new WindowRect(left, top, left + w, top + h), left == 0, scale, scale);

    [Theory]
    [InlineData(0, 0, 0, "#000000")]
    [InlineData(255, 255, 255, "#FFFFFF")]
    [InlineData(1, 171, 205, "#01ABCD")]
    public void ToHex_formats_uppercase_six_digits(byte r, byte g, byte b, string expected) =>
        Assert.Equal(expected, ColorPickerMath.ToHex(r, g, b));

    [Fact]
    public void ToHex_from_packed_value_ignores_alpha()
    {
        Assert.Equal("#336699", ColorPickerMath.ToHex(0xFF336699));
        Assert.Equal("#336699", ColorPickerMath.ToHex(0x00336699));
    }

    [Fact]
    public void ToHex_output_is_classified_as_color_by_clipboard()
    {
        Assert.Equal(ClipboardKind.Color, ClipboardClassifier.Classify(ColorPickerMath.ToHex(12, 200, 7)));
    }

    [Fact]
    public void GridOrigin_centers_cursor_in_odd_grid()
    {
        var (left, top) = ColorPickerMath.GridOrigin(100, 50);
        Assert.Equal((95, 45), (left, top));
        Assert.Equal(60, ColorPickerMath.CenterIndex());
    }

    [Fact]
    public void GridOrigin_may_be_negative_on_monitor_left_of_primary()
    {
        var (left, _) = ColorPickerMath.GridOrigin(-1918, 10);
        Assert.Equal(-1923, left);
    }

    [Fact]
    public void MonitorAt_finds_monitor_in_mixed_layout_and_falls_back_to_nearest()
    {
        var left = Monitor(-1920, 0, 1920, 1080);
        var right = Monitor(0, 0, 3840, 2160, 2.0);
        var list = new[] { left, right };
        Assert.Same(left, ColorPickerMath.MonitorAt(list, -1, 5));
        Assert.Same(right, ColorPickerMath.MonitorAt(list, 0, 5));
        Assert.Same(right, ColorPickerMath.MonitorAt(list, 4000, 100));
        Assert.Null(ColorPickerMath.MonitorAt([], 1, 1));
    }

    [Fact]
    public void OverlayRect_sits_below_right_of_cursor_in_pixels_of_the_monitor_scale()
    {
        var monitor = Monitor(0, 0, 3840, 2160, 2.0);
        var rect = ColorPickerMath.OverlayRect(monitor, 1000, 500, 100, 60);
        Assert.Equal(200, rect.Width);
        Assert.Equal(120, rect.Height);
        Assert.Equal(1048, rect.Left);
        Assert.Equal(548, rect.Top);
    }

    [Fact]
    public void OverlayRect_flips_to_the_other_side_near_right_and_bottom_edges()
    {
        var monitor = Monitor(0, 0, 1920, 1080);
        var rect = ColorPickerMath.OverlayRect(monitor, 1900, 1070, 100, 60);
        Assert.Equal(1900 - 24 - 100, rect.Left);
        Assert.Equal(1070 - 24 - 60, rect.Top);
        Assert.True(rect.Right <= 1920 && rect.Bottom <= 1080);
    }

    [Fact]
    public void OverlayRect_stays_inside_monitor_with_negative_origin()
    {
        var monitor = Monitor(-1920, 0, 1920, 1080);
        var rect = ColorPickerMath.OverlayRect(monitor, -5, 5, 100, 60);
        Assert.True(rect.Left >= -1920 && rect.Right <= 0);
        Assert.True(rect.Top >= 0);
    }

    [Fact]
    public void Default_shortcut_is_free_and_not_system_owned()
    {
        var text = ShortcutBindings.DefaultText(ShortcutAction.ColorPicker);
        Assert.True(Hotkey.TryParse(text, out var hotkey));
        Assert.False(ShortcutConflicts.IsReservedBySystem(hotkey));
        Assert.False(ShortcutConflicts.IsWindowsOwned(hotkey));
        var others = ShortcutBindings.All.Where(a => a != ShortcutAction.ColorPicker && !string.IsNullOrEmpty(ShortcutBindings.DefaultText(a)));
        Assert.DoesNotContain(others, a => Hotkey.TryParse(ShortcutBindings.DefaultText(a), out var h) && h == hotkey);
    }
}
