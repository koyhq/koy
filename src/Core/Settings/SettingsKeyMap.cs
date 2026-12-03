namespace Koy.Core.Settings;

/// <summary>
/// v3 (düz) ayar anahtarlarının v4'teki yeri: tek tablo. Yeni bir v3 alanı eklenmediği sürece bu tablo değişmez
/// (v3 artık donmuş şemadır); tutarlılığı testle korunur: v3 altın dosyasındaki her anahtar burada ya da
/// <see cref="Dropped"/> içinde olmak zorundadır.
/// </summary>
public static class SettingsKeyMap
{
    /// <summary>Düz anahtar → (bölüm, bölümdeki yeni ad).</summary>
    public static IReadOnlyDictionary<string, (string Section, string Name)> V3ToV4 { get; } = Build();

    /// <summary>v4'te karşılığı olmayan, bilerek atılan v3 anahtarları (MonitorTarget v2 kalıntısıydı; v2→v3 adımı tüketir).</summary>
    public static IReadOnlySet<string> Dropped { get; } = new HashSet<string> { "MonitorTarget" };

    /// <summary>Bölüme taşınmayan, kökte kalan anahtarlar.</summary>
    public static IReadOnlySet<string> TopLevel { get; } = new HashSet<string> { "Version" };

    /// <summary>
    /// v3'ten sonra eklenen, kendi ayar satırı olan ViewModel özelliklerinin ayar anahtarı (v3 tablosu donmuş: buraya).
    /// Satırın "değişti" noktası, "yalnız değişenler" ve Gelişmiş listesindeki çift satır önleme bununla bulur.
    /// </summary>
    public static IReadOnlyDictionary<string, (string Section, string Name)> ViewModelKeys { get; } =
        new Dictionary<string, (string Section, string Name)>(StringComparer.Ordinal)
        {
            ["NotchOpenDelayMs"] = ("Notch", "OpenDelayMs"),
            ["NotchCloseDelayMs"] = ("Notch", "CloseDelayMs"),
            ["NotchTabBarStyle"] = ("Notch", "TabBarStyle"),
            ["NotchGraphiteDesign"] = ("Notch", "GraphiteDesign"),
            ["ClockHourFormat"] = ("Notch", "ClockHourFormat"),
            ["ClockShowSeconds"] = ("Notch", "ClockShowSeconds"),
            ["ClockShowDate"] = ("Notch", "ClockShowDate"),
            ["ClockShowWeekNumber"] = ("Notch", "ClockShowWeekNumber"),
            ["ClockFirstDayOfWeek"] = ("Notch", "ClockFirstDayOfWeek"),
            ["ClockCustomDateFormat"] = ("Notch", "ClockCustomDateFormat"),
            ["ClockSecondTimeZoneId"] = ("Notch", "ClockSecondTimeZoneId"),
            ["LiveBackgroundTarget"] = ("Notch", "LiveBackgroundTarget"),
            ["LiveBackgroundSource"] = ("Notch", "LiveBackgroundSource"),
            ["LiveBackgroundPreset"] = ("Notch", "LiveBackgroundPreset"),
            ["LiveBackgroundFilePath"] = ("Notch", "LiveBackgroundFilePath"),
            ["LiveBackgroundScrimPercent"] = ("Notch", "LiveBackgroundScrimPercent"),
            ["VisualizerStyle"] = ("Music", "VisualizerStyle"),
            ["VisualizerColorSource"] = ("Music", "VisualizerColorSource"),
            ["VisualizerBarCount"] = ("Music", "VisualizerBarCount"),
            ["DockGraphiteDesign"] = ("Dock", "GraphiteDesign"),
            ["DockGraphiteTiles"] = ("Dock", "GraphiteTiles"),
            ["DockEdge"] = ("Dock", "Edge"),
            ["DockLengthPercent"] = ("Dock", "LengthPercent"),
            ["DockEdgeOffsetDip"] = ("Dock", "EdgeOffsetDip"),
            ["DockInnerPaddingDip"] = ("Dock", "InnerPaddingDip"),
            ["DockIconSpacingDip"] = ("Dock", "IconSpacingDip"),
            ["DockIndicatorColor"] = ("Dock", "IndicatorColor"),
            ["DockIndicatorCustomColor"] = ("Dock", "IndicatorCustomColor"),
            ["DockIndicatorOnePerWindow"] = ("Dock", "IndicatorOnePerWindow"),
            ["DockBadgeStyle"] = ("Dock", "BadgeStyle"),
            ["DockBadgeCorner"] = ("Dock", "BadgeCorner"),
            ["DockBadgeColor"] = ("Dock", "BadgeColor"),
            ["DockBadgeCustomColor"] = ("Dock", "BadgeCustomColor"),
            ["DockRevealTrigger"] = ("Dock", "RevealTrigger"),
            ["DockRevealDelayMs"] = ("Dock", "RevealDelayMs"),
            ["DockHiddenEdgeLine"] = ("Dock", "HiddenEdgeLine"),
            ["DockLeftClickAction"] = ("Dock", "LeftClickAction"),
            ["DockWindowMonitorScope"] = ("Dock", "WindowMonitorScope"),
            ["DockGroupingMode"] = ("Dock", "GroupingMode"),
            ["DockLabelMode"] = ("Dock", "LabelMode"),
            ["DockNewTrayIconVisibility"] = ("Dock", "NewTrayIconVisibility"),
            ["KoyWindowGraphiteDesign"] = ("Appearance", "GraphiteWindow"),
            ["UiScalePercent"] = ("Appearance", "UiScalePercent"),
            ["UiFontFamily"] = ("Appearance", "FontFamily"),
            ["BaseFontSize"] = ("Appearance", "BaseFontSize"),
            ["IconPack"] = ("Appearance", "IconPack"),
            ["IconPackFolder"] = ("Appearance", "IconPackFolder"),
            ["UiFontWeight"] = ("Appearance", "FontWeight"),
            ["ClockFontFamily"] = ("Appearance", "ClockFontFamily"),
            ["UserStyleOverridesEnabled"] = ("Appearance", "UserStyleOverridesEnabled"),
        };

    /// <summary>ViewModel özellik adından ayar anahtarı: önce v3 tablosu, sonra <see cref="ViewModelKeys"/>.</summary>
    public static bool TryGetSettingKey(string viewModelProperty, out (string Section, string Name) key) =>
        V3ToV4.TryGetValue(viewModelProperty, out key) || ViewModelKeys.TryGetValue(viewModelProperty, out key);

    /// <summary>Kendi ayar satırı olan bütün anahtarlar ("Bölüm.Alan"): Gelişmiş listesi bunları göstermez.</summary>
    public static IEnumerable<string> DedicatedKeys =>
        V3ToV4.Values.Concat(ViewModelKeys.Values).Select(v => $"{v.Section}.{v.Name}").Distinct(StringComparer.Ordinal);

    private static Dictionary<string, (string Section, string Name)> Build()
    {
        var map = new Dictionary<string, (string, string)>();

        void Add(string section, params string[] keys)
        {
            // "DockShowTray" gibi düz anahtar → bölümdeki yeni ad ("ShowTray"); eşlemesi açık yazılmış anahtarlar "eski=yeni".
            foreach (var key in keys)
            {
                var parts = key.Split('=');
                map[parts[0]] = (section, parts.Length == 2 ? parts[1] : parts[0]);
            }
        }

        Add("General", "Language", "FirstRunCompleted", "LastSeenVersion", "AutoCheckUpdates", "AutoInstallUpdates", "UpdateChannel",
            "TemperatureUnit", "WindSpeedUnit", "NetworkSpeedUnit", "DeveloperMode");
        Add("Appearance", "Theme", "AccentColor", "UseWindowsAccent", "CornerRadius", "AnimationSpeed",
            "RespectReduceMotion", "BatterySaverReduceMotion", "Material", "MaterialReadabilityGuard");
        Add("Dock", "DockEnabled=Enabled", "HideWindowsTaskbar", "DockVisibility=Visibility", "DockStyle=Style",
            "DockIconAlignment=IconAlignment", "DockProximity=Proximity", "DockHideInFullscreen=HideInFullscreen",
            "DockEdgeReveal=EdgeReveal", "DockHoverMagnify=HoverMagnify", "DockShowStartButton=ShowStartButton",
            "DockStartIcon=StartIcon", "DockStartIconPath=StartIconPath", "DockShowFolders=ShowFolders",
            "DockShowRecents=ShowRecents", "DockShowTray=ShowTray", "DockSmallTray=SmallTray", "DockShowBadges=ShowBadges",
            "DockThumbnailPreview=ThumbnailPreview", "DockThumbnailDelayMs=ThumbnailDelayMs", "DockDodgeDelayMs=DodgeDelayMs",
            "DockIconSize=IconSize", "DockIndicatorStyle=IndicatorStyle", "MiddleClickAction",
            "DockTaskbarSearch=TaskbarSearch", "DockTaskbarShowTaskView=TaskbarShowTaskView", "DockTaskbarShowWidgets=TaskbarShowWidgets",
            "DockTaskbarShowFlashing=TaskbarShowFlashing", "DockTaskbarClockSeconds=TaskbarClockSeconds",
            "DockTaskbarShowDesktopCorner=TaskbarShowDesktopCorner");
        Add("DockItems", "DockPinnedOrder=PinnedOrder", "DockFolders=Folders");
        Add("Notch", "NotchEnabled=Enabled", "NotchVisibility=Visibility", "NotchStyle=Style", "NotchOpenBehavior=OpenBehavior",
            "IdleDisplayMode=IdleDisplay", "WheelAction", "NotchHideInFullscreen=HideInFullscreen", "NotchEdgeLine=EdgeLine", "NotchEdgeLineColor=EdgeLineColor", "NotchEdgeLineThickness=EdgeLineThickness",
            "NotchFollowsMaterial=FollowsMaterial", "ShowVolumeOsd", "ShowBrightnessOsd", "ShowPrivacyIndicator",
            "NotchShowNotifications=ShowNotifications", "NotchNotificationsHideBody=NotificationsHideBody", "NotchShowScreenshotCard=ShowScreenshotCard",
            "NotchCollapsedBackground=CollapsedBackground",
            "EnabledPanels", "ControlCenterLayout");
        Add("Music", "MusicShowWaveform=ShowWaveform", "MusicCardStyle=CardStyle", "MusicLyricsEnabled=LyricsEnabled");
        Add("Displays", "Monitors", "NewScreenDefault");
        Add("Shortcuts", "ShortcutToggleNotch=ToggleNotch", "ShortcutOpenShelf=OpenShelf", "ShortcutToggleDock=ToggleDock",
            "ShortcutOpenMenu=OpenMenu", "ShortcutPlayPause=PlayPause", "ShortcutOpenSearch=OpenSearch",
            "ShortcutOpenSearchClipboard=OpenSearchClipboard", "ShortcutVoiceCommand=VoiceCommand", "ShortcutColorPicker=ColorPicker");
        Add("HotCorners", "HotCornerTopLeft=TopLeft", "HotCornerTopRight=TopRight", "HotCornerBottomLeft=BottomLeft",
            "HotCornerBottomRight=BottomRight", "HotCornerDwellMs=DwellMs", "HotCornerDisableInFullscreen=DisableInFullscreen");
        Add("Voice", "VoiceHarness=Harness", "VoiceClaudePermission=ClaudePermission", "VoiceModel=Model",
            "VoiceCustomCommand=CustomCommand", "VoiceWorkingDirectory=WorkingDirectory", "VoiceTimeoutSeconds=TimeoutSeconds");
        Add("Search", "SearchRetainPrior=RetainPrior", "SearchHistoryMode=HistoryMode", "SearchDisabledSources=DisabledSources",
            "SearchPinned=Pinned");
        Add("Focus", "PomodoroWorkMinutes", "PomodoroShortBreakMinutes", "PomodoroLongBreakMinutes", "KeepAwakeDuringFocus");
        Add("Weather", "WeatherRefreshInterval=RefreshInterval", "WeatherLatitude=Latitude", "WeatherLongitude=Longitude",
            "WeatherCity=City", "WeatherLocationSource=LocationSource", "WeatherUseLocation=UseLocation",
            "WeatherLocationUpdatedUnix=LocationUpdatedUnix");
        Add("Clipboard", "ClipboardHistoryEnabled=HistoryEnabled");
        Add("QuickLaunch", "QuickLaunchItems=Items");

        return map;
    }
}
