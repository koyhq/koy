using Koy.Core.Animation;
using Koy.Core.Appearance;
using Koy.Core.Dock;
using Koy.Core.Notch;
using Koy.Core.Settings;

namespace Koy.Core.Tests.Appearance;

public class KoyWindowGraphiteTests
{
    [Fact]
    public void Flag_is_off_by_default()
    {
        Assert.False(new AppearanceSettings().GraphiteWindow);
        Assert.False(new AppSettings().Appearance.GraphiteWindow);
    }

    [Fact]
    public void Six_pages_in_sidebar_order()
    {
        Assert.Equal(
            [KoyGraphitePage.General, KoyGraphitePage.Notch, KoyGraphitePage.Dock, KoyGraphitePage.Appearance, KoyGraphitePage.DisplaysShortcuts, KoyGraphitePage.About],
            KoyWindowGraphite.Order);
    }

    [Fact]
    public void Every_classic_page_lands_on_exactly_one_new_page()
    {
        var all = KoyWindowGraphite.Order.SelectMany(KoyWindowGraphite.Sections).ToList();
        Assert.Equal(KoyWindowPageIndex.Count, all.Count);
        Assert.Equal(Enumerable.Range(0, KoyWindowPageIndex.Count), all.Order());
    }

    [Theory]
    [InlineData(KoyWindowPageIndex.General, KoyGraphitePage.General)]
    [InlineData(KoyWindowPageIndex.Performance, KoyGraphitePage.General)]
    [InlineData(KoyWindowPageIndex.Notch, KoyGraphitePage.Notch)]
    [InlineData(KoyWindowPageIndex.Dock, KoyGraphitePage.Dock)]
    [InlineData(KoyWindowPageIndex.Appearance, KoyGraphitePage.Appearance)]
    [InlineData(KoyWindowPageIndex.Extensions, KoyGraphitePage.Appearance)]
    [InlineData(KoyWindowPageIndex.Displays, KoyGraphitePage.DisplaysShortcuts)]
    [InlineData(KoyWindowPageIndex.Shortcuts, KoyGraphitePage.DisplaysShortcuts)]
    [InlineData(KoyWindowPageIndex.Dictation, KoyGraphitePage.DisplaysShortcuts)]
    [InlineData(KoyWindowPageIndex.About, KoyGraphitePage.About)]
    [InlineData(KoyWindowPageIndex.Advanced, KoyGraphitePage.About)]
    public void Burhans_mapping(int classic, KoyGraphitePage page) => Assert.Equal(page, KoyWindowGraphite.PageOf(classic));

    [Fact]
    public void Primary_section_is_the_first_and_sections_keep_page_order()
    {
        foreach (var page in KoyWindowGraphite.Order)
        {
            var sections = KoyWindowGraphite.Sections(page);
            Assert.Equal(sections[0], KoyWindowGraphite.PrimaryIndex(page));
            // Dizinler artan sırada: PagesHost satırları dizin sırasında, bölümler sayfada bu sırayla alt alta durur.
            Assert.Equal(sections.Order(), sections);
            Assert.Equal(page, KoyWindowGraphite.PageOf(KoyWindowGraphite.PrimaryIndex(page)));
        }
    }

    [Fact]
    public void Unknown_index_falls_back_to_general() => Assert.Equal(KoyGraphitePage.General, KoyWindowGraphite.PageOf(42));

    [Fact]
    public void Only_sections_of_the_selected_page_are_visible()
    {
        Assert.True(KoyWindowGraphite.IsSectionVisible(KoyWindowPageIndex.Performance, KoyGraphitePage.General, false, false));
        Assert.False(KoyWindowGraphite.IsSectionVisible(KoyWindowPageIndex.Performance, KoyGraphitePage.Notch, false, false));
        Assert.True(KoyWindowGraphite.IsSectionVisible(KoyWindowPageIndex.Dictation, KoyGraphitePage.DisplaysShortcuts, false, false));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void Advanced_list_needs_developer_mode_and_an_open_section(bool developer, bool shown, bool visible) =>
        Assert.Equal(visible, KoyWindowGraphite.IsSectionVisible(KoyWindowPageIndex.Advanced, KoyGraphitePage.About, developer, shown));

    [Theory]
    [InlineData(KoyWindowPageIndex.General, true)]
    [InlineData(KoyWindowPageIndex.Notch, true)]
    [InlineData(KoyWindowPageIndex.Dock, true)]
    [InlineData(KoyWindowPageIndex.Appearance, true)]
    [InlineData(KoyWindowPageIndex.Displays, false)]
    [InlineData(KoyWindowPageIndex.Shortcuts, false)]
    [InlineData(KoyWindowPageIndex.About, false)]
    public void Sub_tabs_move_into_the_advanced_section_only_on_pages_that_have_them(int classic, bool moves) =>
        Assert.Equal(moves, KoyWindowGraphite.MovesSubTabsToAdvanced(classic));

    [Fact]
    public void Live_preview_on_notch_dock_and_appearance()
    {
        Assert.Equal(
            [KoyGraphitePage.Notch, KoyGraphitePage.Dock, KoyGraphitePage.Appearance],
            KoyWindowGraphite.Order.Where(KoyWindowGraphite.HasLivePreview));
    }

    [Fact]
    public void Search_badge_names_the_new_page_and_the_advanced_section()
    {
        Assert.Equal((KoyGraphitePage.General, false), KoyWindowGraphite.Badge(KoyWindowPageIndex.Performance, false));
        Assert.Equal((KoyGraphitePage.Notch, true), KoyWindowGraphite.Badge(KoyWindowPageIndex.Notch, true));
        Assert.Equal((KoyGraphitePage.About, true), KoyWindowGraphite.Badge(KoyWindowPageIndex.Advanced, false));
    }

    [Theory]
    [InlineData(KoyWindowGraphite.AdvancedOpenSeconds)]
    [InlineData(KoyWindowGraphite.AdvancedCloseSeconds)]
    [InlineData(KoyWindowGraphite.ToggleSeconds)]
    [InlineData(KoyWindowGraphite.PreviewSeconds)]
    public void Critically_damped_spring_settles_in_the_design_duration_without_overshoot(double seconds)
    {
        var k = KoyWindowGraphite.StiffnessFor(seconds);
        var spring = new Spring(0)
        {
            Stiffness = k,
            RestThreshold = KoyWindowGraphite.UnitRestThreshold,
            VelocityThreshold = KoyWindowGraphite.VelocityThresholdFor(k, KoyWindowGraphite.UnitRestThreshold),
        };
        spring.Damping = spring.CriticalDamping;
        spring.Target = 1;

        const double frame = 1.0 / 60;
        var elapsed = 0.0;
        var max = 0.0;
        while (spring.Step(frame))
        {
            elapsed += frame;
            max = Math.Max(max, spring.Value);
            Assert.True(elapsed < 1, "yay durmadı");
        }

        elapsed += frame;
        Assert.InRange(elapsed, seconds - 2 * frame, seconds + 2 * frame);
        Assert.True(max <= 1 + 1e-9, "geri sekme");
    }

    [Fact]
    public void Stiffness_rejects_nonsense()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => KoyWindowGraphite.StiffnessFor(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => KoyWindowGraphite.StiffnessFor(0.2, 1));
    }

    [Fact]
    public void Shorter_motion_means_stiffer_spring() =>
        Assert.True(KoyWindowGraphite.StiffnessFor(KoyWindowGraphite.AdvancedCloseSeconds) > KoyWindowGraphite.StiffnessFor(KoyWindowGraphite.AdvancedOpenSeconds));

    [Fact]
    public void Frame_cap_matches_notch_and_dock()
    {
        Assert.Equal(NotchGraphite.MaxFramesPerSecond, KoyWindowGraphite.MaxFramesPerSecond);
        Assert.True(KoyWindowGraphite.MinFrameInterval is > 0.014 and < 1.0 / 60);
    }

    [Theory]
    [InlineData(22000, true)]
    [InlineData(26200, true)]
    [InlineData(19045, false)]
    public void Depth_only_on_windows_11(int build, bool depth) => Assert.Equal(depth, KoyWindowGraphite.UsesDepth(build));

    [Fact]
    public void Dark_palette_uses_the_design_values()
    {
        var p = KoyWindowGraphite.Palette(dark: true, depth: true);
        Assert.Equal("#131214", p.Island);
        Assert.Equal("#111012", p.Shell);
        Assert.Equal("#1C1B1E", p.Tile);
        Assert.Equal("#2A2729", p.Raised);
        Assert.Equal("#0E0D0F", p.Well);
        Assert.Equal("#F5F4F2", p.Text);
        Assert.Equal("#ACA8A2", p.TextSecondary);
        Assert.Equal("#1AFFFFFF", p.EdgeLight);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Windows_10_has_flat_edges(bool dark)
    {
        var p = KoyWindowGraphite.Palette(dark, depth: false);
        Assert.Equal(p.Hairline, p.EdgeLight);
        Assert.Equal(p.Hairline, p.EdgeShadow);
        Assert.NotEqual("#00000000", p.Hairline);
    }

    [Fact]
    public void Light_palette_keeps_the_layer_order()
    {
        var p = KoyWindowGraphite.Palette(dark: false, depth: true);
        // Kabarık > karo > ada > oyuk (açık tonda parlaklık sırası).
        Assert.True(Luma(p.Raised) >= Luma(p.Tile));
        Assert.True(Luma(p.Tile) > Luma(p.Island));
        Assert.True(Luma(p.Island) > Luma(p.Well));
        Assert.True(Luma(p.Text) < Luma(p.TextSecondary));
    }

    [Fact]
    public void Tiles_stay_more_opaque_than_the_window_on_glass()
    {
        Assert.Equal(0xFF, KoyWindowGraphite.TileAlpha(MaterialLevel.Solid));
        Assert.True(KoyWindowGraphite.TileAlpha(MaterialLevel.Glass) > MaterialSetting.SurfaceAlpha(MaterialLevel.Glass));
        Assert.True(KoyWindowGraphite.TileAlpha(MaterialLevel.Frosted) > MaterialSetting.SurfaceAlpha(MaterialLevel.Frosted));
    }

    [Fact]
    public void Radii_follow_the_corner_setting()
    {
        Assert.Equal(new KoyGraphiteRadii(12, 10, 5), KoyWindowGraphite.Radii(CornerStyle.Standard));
        Assert.True(KoyWindowGraphite.Radii(CornerStyle.Sharp).Row < KoyWindowGraphite.Radii(CornerStyle.Standard).Row);
        Assert.True(KoyWindowGraphite.Radii(CornerStyle.Round).Row > KoyWindowGraphite.Radii(CornerStyle.Standard).Row);
    }

    [Fact]
    public void Hovered_option_wins_over_the_selection()
    {
        Assert.Equal(MaterialLevel.Glass, KoyWindowGraphite.Shown(MaterialLevel.Glass, null));
        Assert.Equal(MaterialLevel.Solid, KoyWindowGraphite.Shown(MaterialLevel.Glass, (MaterialLevel?)MaterialLevel.Solid));
    }

    // ---- Önizleme ----

    [Fact]
    public void Mini_notch_floats_with_a_full_pill_and_pins_with_bottom_corners()
    {
        var floating = KoyGraphitePreview.NotchShape(NotchStyleMode.Floating, false, IdleDisplayMode.ClockAndBattery);
        Assert.Equal(KoyGraphitePreview.NotchFloatingTop, floating.Top);
        Assert.Equal(floating.Height / 2, floating.TopRadius);
        Assert.Equal(floating.Height / 2, floating.BottomRadius);

        var pinned = KoyGraphitePreview.NotchShape(NotchStyleMode.Pinned, false, IdleDisplayMode.ClockAndBattery);
        Assert.Equal(0, pinned.Top);
        Assert.Equal(0, pinned.TopRadius);
        Assert.Equal(KoyGraphitePreview.NotchPinnedRadius, pinned.BottomRadius);
    }

    [Fact]
    public void Graphite_notch_is_always_floating_in_the_preview() =>
        Assert.Equal(KoyGraphitePreview.NotchFloatingTop, KoyGraphitePreview.NotchShape(NotchStyleMode.Pinned, true, IdleDisplayMode.ClockOnly).Top);

    [Fact]
    public void Mini_notch_width_follows_the_idle_content()
    {
        double W(IdleDisplayMode m) => KoyGraphitePreview.NotchShape(NotchStyleMode.Floating, false, m).Width;
        Assert.True(W(IdleDisplayMode.RingClockDay) > W(IdleDisplayMode.ClockAndBattery));
        Assert.True(W(IdleDisplayMode.ClockAndBattery) > W(IdleDisplayMode.ClockOnly));
        Assert.True(W(IdleDisplayMode.ClockOnly) > W(IdleDisplayMode.Nothing));
    }

    [Theory]
    [InlineData(IdleDisplayMode.ClockAndBattery, MiniNotchContent.ClockAndBattery)]
    [InlineData(IdleDisplayMode.RingClockDay, MiniNotchContent.RingClockDay)]
    [InlineData(IdleDisplayMode.ClockOnly, MiniNotchContent.ClockOnly)]
    [InlineData(IdleDisplayMode.Nothing, MiniNotchContent.Nothing)]
    public void Mini_notch_content(IdleDisplayMode idle, MiniNotchContent content) =>
        Assert.Equal(content, KoyGraphitePreview.NotchContent(idle));

    [Theory]
    [InlineData(NotchCollapsedBackground.Default, MiniNotchTint.None)]
    [InlineData(NotchCollapsedBackground.AlbumColor, MiniNotchTint.Album)]
    [InlineData(NotchCollapsedBackground.Ambient, MiniNotchTint.Ambient)]
    public void Mini_notch_tint(NotchCollapsedBackground bg, MiniNotchTint tint) => Assert.Equal(tint, KoyGraphitePreview.NotchTint(bg));

    [Theory]
    [InlineData(DockProximityMode.ReserveSpace, true, true, false, true)]
    [InlineData(DockProximityMode.DockDown, true, true, false, false)]
    [InlineData(DockProximityMode.Dodge, false, false, true, false)]
    [InlineData(DockProximityMode.AlwaysHidden, false, false, true, false)]
    [InlineData(DockProximityMode.AlwaysFloating, true, false, false, false)]
    public void Mini_dock_shows_what_each_proximity_mode_does(DockProximityMode mode, bool shown, bool attached, bool handle, bool windowAbove)
    {
        var scene = KoyGraphitePreview.DockScene(DockStyleMode.FloatingCapsule, mode);
        Assert.False(scene.FullWidth);
        Assert.Equal(shown, scene.Shown);
        Assert.Equal(attached, scene.Attached);
        Assert.Equal(handle, scene.HandleOnly);
        Assert.Equal(windowAbove, scene.WindowEndsAboveDock);
        Assert.Equal(mode.ToString(), scene.Note.ToString());
    }

    [Fact]
    public void Full_width_mini_dock_ignores_the_capsule_proximity_mode()
    {
        foreach (var mode in Enum.GetValues<DockProximityMode>())
        {
            var scene = KoyGraphitePreview.DockScene(DockStyleMode.FullWidth, mode);
            Assert.True(scene.FullWidth && scene.Shown && scene.Attached && scene.WindowEndsAboveDock);
            Assert.Equal(MiniDockNote.FullWidth, scene.Note);
        }
    }

    [Theory]
    [InlineData(AppTheme.Dark, false, true)]
    [InlineData(AppTheme.Light, true, false)]
    [InlineData(AppTheme.System, true, true)]
    [InlineData(AppTheme.System, false, false)]
    public void Mini_desktop_theme_follows_the_system_on_system(AppTheme theme, bool systemDark, bool dark) =>
        Assert.Equal(dark, KoyGraphitePreview.DesktopLook(theme, systemDark, MaterialLevel.Solid, CornerStyle.Standard, true).Dark);

    [Fact]
    public void Mini_desktop_material_and_corner()
    {
        var solid = KoyGraphitePreview.DesktopLook(AppTheme.Dark, true, MaterialLevel.Solid, CornerStyle.Round, true);
        var glass = KoyGraphitePreview.DesktopLook(AppTheme.Dark, true, MaterialLevel.Glass, CornerStyle.Sharp, false);
        Assert.Equal(1, solid.SurfaceOpacity);
        Assert.True(glass.SurfaceOpacity < 1);
        Assert.True(solid.WindowRadius > glass.WindowRadius);
        Assert.False(glass.Depth);
    }

    [Fact]
    public void Knob_scale_x_stretches_then_squashes_and_settles_at_one()
    {
        Assert.Equal(1.12, KoyWindowGraphite.KnobScaleX(0), 3);
        Assert.Equal(0.96, KoyWindowGraphite.KnobScaleX(0.65), 3);
        Assert.Equal(1.0, KoyWindowGraphite.KnobScaleX(1.0), 3);
        Assert.Equal(1.0, KoyWindowGraphite.KnobScaleX(1.5), 3);
    }

    private static double Luma(string hex)
    {
        var s = hex.TrimStart('#');
        if (s.Length == 8)
            s = s[2..];
        var r = Convert.ToInt32(s[..2], 16);
        var g = Convert.ToInt32(s[2..4], 16);
        var b = Convert.ToInt32(s[4..6], 16);
        return 0.2126 * r + 0.7152 * g + 0.0722 * b;
    }
}
