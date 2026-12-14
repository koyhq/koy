using System.Reflection;
using Koy.Core.Dock;
using Koy.Core.Dock.SystemArea;
using Koy.Core.Settings;

namespace Koy.Core.Tests.Dock;

public class DockSettingsMatrixTests
{
    private static IEnumerable<PropertyInfo> DockProperties => typeof(DockSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanWrite);

    [Fact]
    public void Every_dock_setting_has_a_scope()
    {
        var missing = DockProperties.Select(p => p.Name).Where(n => !DockSettingsMatrix.Keys.Contains(n)).ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public void Matrix_has_no_unknown_setting_names()
    {
        var names = DockProperties.Select(p => p.Name).ToHashSet();
        foreach (var key in DockSettingsMatrix.Keys)
            Assert.Contains(key, names);
    }

    [Fact]
    public void Settings_pinned_by_the_windows_style_are_capsule_only()
    {
        // Alanlar varsayÄ±landan farklÄ± deÄŸerlere getirilip ApplyWindowsStyle'Ä±n hangilerini deÄŸiÅŸtirdiÄŸine bakÄ±lÄ±r.
        var user = new DockSettings
        {
            IconSize = 40, IconSpacingDip = 0, HoverMagnify = true,
            ShowStartButton = false, StartIcon = DockStartIcon.Koy, ShowFolders = true, ShowRecents = true,
            LengthPercent = 60, GroupingMode = DockGroupingMode.Never, LeftClickAction = DockLeftClickAction.CycleWindows, IconAlignment = DockIconAlignment.Right
        };
        var pinned = TaskbarLayout.ApplyWindowsStyle(user);

        foreach (var p in DockProperties)
        {
            if (Equals(p.GetValue(user), p.GetValue(pinned)))
                continue;

            // Hizalama Orta/Sol'a eÅŸlenir (tam geniÅŸlikte geÃ§erli ayar); Ã¶teki sabitlenenler tam geniÅŸlikte geÃ§ersizdir.
            if (p.Name == nameof(DockSettings.IconAlignment))
                continue;

            var scope = DockSettingsMatrix.ScopeOf(p.Name);
            Assert.True(scope is DockSettingScope.CapsuleOnly or DockSettingScope.Never, $"{p.Name} tam geniÅŸlikte sabitleniyor ama tam geniÅŸlikte gÃ¶rÃ¼nÃ¼r");
        }
    }

    [Fact]
    public void Every_capsule_only_setting_is_pinned_in_full_width()
    {
        // Tam geniÅŸlikte gizlenen ayar orada Ã§alÄ±ÅŸma anÄ±nda da etkisiz olmalÄ±: gizli satÄ±r sÄ±zarsa kullanÄ±cÄ± onu ne gÃ¶rÃ¼r ne
        // dÃ¼zeltebilir (kapsÃ¼lde 20 DIP kenar uzaklÄ±ÄŸÄ± tam geniÅŸlik Ã§ubuÄŸu havada bÄ±rakÄ±yordu, tepsi kapalÄ±ysa tepsi kayboluyordu).
        // KullanÄ±cÄ± her kapsÃ¼l ayarÄ±nÄ± varsayÄ±landan farklÄ± seÃ§miÅŸ: sabitlenmiÅŸ deÄŸer kullanÄ±cÄ±nÄ±n seÃ§iminden baÄŸÄ±msÄ±z olmalÄ±.
        var user = new DockSettings
        {
            Style = DockStyleMode.FullWidth,
            EdgeOffsetDip = 20, InnerPaddingDip = 12, IconSpacingDip = 13, IconSize = 40, HoverMagnify = false,
            EdgeReveal = false, RevealTrigger = DockRevealTrigger.EdgeTouch, RevealDelayMs = 900, HiddenEdgeLine = true, DodgeDelayMs = 900,
            ShowStartButton = false, StartIcon = DockStartIcon.Custom, StartIconPath = @"C:\x.png", ShowFolders = false, ShowRecents = false,
            ShowTray = false, SmallTray = false, BadgeStyle = DockBadgeStyle.DotOnly, GroupingMode = DockGroupingMode.Never,
            LeftClickAction = DockLeftClickAction.CycleWindows,
        };
        var pinned = TaskbarLayout.Effective(user);
        var pinnedDefault = TaskbarLayout.Effective(new DockSettings { Style = DockStyleMode.FullWidth });

        foreach (var p in DockProperties.Where(p => DockSettingsMatrix.ScopeOf(p.Name) == DockSettingScope.CapsuleOnly))
        {
            // YakÄ±nlÄ±k kendi eÅŸlemesiyle (DockProximityMapping) tam geniÅŸlikte "otomatik gizle" anahtarÄ±na dÃ¶nÃ¼ÅŸÃ¼r.
            if (p.Name == nameof(DockSettings.Proximity))
                continue;

            Assert.True(!Equals(p.GetValue(user), p.GetValue(new DockSettings())), $"{p.Name}: testte kullanÄ±cÄ± deÄŸeri varsayÄ±lanla aynÄ±");
            Assert.True(Equals(p.GetValue(pinned), p.GetValue(pinnedDefault)), $"{p.Name}: tam geniÅŸlikte gizli ama kullanÄ±cÄ± deÄŸeri sÄ±zÄ±yor");
        }

        Assert.Equal(0, pinned.EdgeOffsetDip);   // Windows gÃ¶rev Ã§ubuÄŸu ekran kenarÄ±na yapÄ±ÅŸÄ±k
        Assert.True(pinned.ShowTray);            // Windows Ã§ubuÄŸu tam geniÅŸlikte hep gizli: tepsi dock'ta kalmalÄ±
    }

    [Theory]
    [InlineData(DockStyleMode.FullWidth, DockEdge.Bottom, true)]
    [InlineData(DockStyleMode.FullWidth, DockEdge.Left, true)]     // dikey tam geniÅŸlik de aynÄ± ayarlarÄ± gizler
    [InlineData(DockStyleMode.FloatingCapsule, DockEdge.Bottom, false)]
    public void Effective_pins_only_full_width(DockStyleMode style, DockEdge edge, bool pinned)
    {
        var user = new DockSettings { Style = style, Edge = edge, EdgeOffsetDip = 20, ShowTray = false };
        var effective = TaskbarLayout.Effective(user);

        Assert.Equal(pinned ? 0 : 20, effective.EdgeOffsetDip);
        Assert.Equal(pinned, effective.ShowTray);
        Assert.Equal(20, user.EdgeOffsetDip);   // dosyadaki deÄŸer korunur
    }

    [Theory]
    // 0.3 Grafit yatay tam genişlik: sağ sistem alanı var (saat saniyesi, masaüstü köşesi).
    [InlineData(DockEdge.Bottom, true)]
    [InlineData(DockEdge.Top, true)]
    // Dikey tam genişlik: sistem alanı yok.
    [InlineData(DockEdge.Left, false)]
    public void System_area_settings_match_dock_surface(DockEdge edge, bool systemArea)
    {
        var dock = new DockSettings { Style = DockStyleMode.FullWidth, Edge = edge };

        Assert.Equal(systemArea, DockSettingsMatrix.HasSystemArea(dock));
        foreach (var setting in new[] { nameof(DockSettings.TaskbarClockSeconds), nameof(DockSettings.TaskbarShowDesktopCorner) })
            Assert.Equal(systemArea, DockSettingsMatrix.IsApplicable(setting, dock));

        // Yanıp sönen uygulama ve hiza Grafit şeritte de geçerli.
        Assert.True(DockSettingsMatrix.IsApplicable(nameof(DockSettings.TaskbarShowFlashing), dock));
    }

    [Fact]
    public void Graphite_island_keeps_settings_it_still_uses()
    {
        var graphite = new DockSettings();

        foreach (var setting in new[]
                 {
                     nameof(DockSettings.IconSize), nameof(DockSettings.HoverMagnify), nameof(DockSettings.ShowBadges),
                     nameof(DockSettings.BadgeStyle), nameof(DockSettings.Proximity), nameof(DockSettings.GraphiteTiles),
                 })
            Assert.True(DockSettingsMatrix.IsApplicable(setting, graphite), setting);
    }

    [Theory]
    [InlineData(nameof(DockSettings.LengthPercent), false, false)]     // hiÃ§bir stilde gÃ¶sterilmez (Windows'ta yok, kapsÃ¼lde etkisizdi)
    [InlineData(nameof(DockSettings.InnerPaddingDip), true, false)]    // tam geniÅŸlikte etkisizdi: tam geniÅŸlikte gizle
    [InlineData(nameof(DockSettings.HoverMagnify), true, false)]
    [InlineData(nameof(DockSettings.IconAlignment), false, true)]
    [InlineData(nameof(DockSettings.Edge), true, true)]
    [InlineData(nameof(DockSettings.ShowBadges), true, true)]
    public void Applicability_follows_the_scope(string setting, bool capsule, bool fullWidth)
    {
        Assert.Equal(capsule, DockSettingsMatrix.IsApplicable(setting, DockStyleMode.FloatingCapsule));
        Assert.Equal(fullWidth, DockSettingsMatrix.IsApplicable(setting, DockStyleMode.FullWidth));
    }

    [Fact]
    public void Unknown_setting_is_treated_as_applicable_everywhere()
    {
        Assert.True(DockSettingsMatrix.IsApplicable("YeniAyar", DockStyleMode.FullWidth));
        Assert.True(DockSettingsMatrix.IsApplicable("YeniAyar", DockStyleMode.FloatingCapsule));
    }

    [Fact]
    public void Windows_taskbar_settings_default_to_the_windows_defaults()
    {
        var d = new DockSettings();
        Assert.True(d.TaskbarShowFlashing);
        Assert.False(d.TaskbarClockSeconds);
        Assert.True(d.TaskbarShowDesktopCorner);
    }

    // ---- GÃ¶rev Ã§ubuÄŸu ayarlarÄ±nÄ±n dÃ¼zene etkisi ----

    [Fact]
    public void Desktop_corner_follows_its_setting()
    {
        var off = TaskbarLayout.Resolve(true, false, DockIconAlignment.Center, true, true, showDesktopCorner: false);

        Assert.False(off.SystemArea.ShowDesktopStrip);
        Assert.True(off.SystemArea.ShowClock);   // saat ve zil kapatılamaz

        var def = TaskbarLayout.Resolve(true, false, DockIconAlignment.Center, true, true);
        Assert.True(def.SystemArea.ShowDesktopStrip);
    }

    [Fact]
    public void Clock_seconds_change_the_format_and_the_tick()
    {
        var now = new DateTime(2026, 11, 22, 18, 34, 5, 250);
        var tr = new System.Globalization.CultureInfo("tr-TR");

        Assert.Equal("18:34", SystemClockText.Time(now, tr));
        Assert.Equal("18:34:05", SystemClockText.Time(now, tr, showSeconds: true));
        Assert.True(SystemClockText.DelayToNextTick(now, showSeconds: true) < TimeSpan.FromSeconds(1.1));
        Assert.True(SystemClockText.DelayToNextTick(now, showSeconds: false) > TimeSpan.FromSeconds(50));
    }

    [Fact]
    public void Windows_style_pins_grouping_to_always_and_the_windows_left_click()
    {
        var w = TaskbarLayout.ApplyWindowsStyle(new DockSettings { GroupingMode = DockGroupingMode.Never, LeftClickAction = DockLeftClickAction.CycleWindows });

        Assert.Equal(DockGroupingMode.Always, w.GroupingMode);
        Assert.Equal(DockLeftClickAction.MinimizeIfActive, w.LeftClickAction);
    }

    [Fact]
    public void Windows_style_pins_the_length_to_the_full_screen_width_without_touching_the_user_value()
    {
        var user = new DockSettings { LengthPercent = 60 };

        Assert.Equal(100, TaskbarLayout.ApplyWindowsStyle(user).LengthPercent);
        Assert.Equal(60, user.LengthPercent);   // dosyadaki deÄŸer korunur
    }
}
