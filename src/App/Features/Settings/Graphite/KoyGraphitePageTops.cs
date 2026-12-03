using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Koy.App.Resources;
using Koy.Core.Appearance;
using Koy.Core.Dock;
using Koy.Core.Notch;

namespace Koy.App.Features.Settings.Graphite;

/// <summary>
/// Çentik, Dock ve Görünüm sayfalarının üstü: canlı önizleme + küçük resimli seçenek kartları (tasarımın üst yarısı).
/// Kartlar ViewModel'in aynı özelliklerine yazar; önizleme üzerine gelinen kartı seçim yapılmadan gösterir
/// (<see cref="KoyWindowGraphite.Shown{T}"/>). Ayarın tam satırı sayfanın Gelişmiş bölümünde kalır.
/// Yalnız bayrak açıkken kurulur; kaldırılınca ViewModel aboneliği çözülür.
/// </summary>
public abstract class KoyGraphitePageTop : StackPanel, IDisposable
{
    private readonly HashSet<string> _watched;
    private bool _ready;

    protected KoyGraphitePageTop(KoyWindowViewModel vm, params string[] watched)
    {
        Vm = vm;
        _watched = [.. watched];
        Vm.PropertyChanged += OnVmChanged;
    }

    protected KoyWindowViewModel Vm { get; }

    protected List<KoyOptionCardGroup> Groups { get; } = [];

    /// <summary>Kartlar ve önizleme kurulduktan sonra alt sınıf çağırır.</summary>
    protected void Ready()
    {
        _ready = true;
        foreach (var group in Groups)
            group.HoverChanged += () => Refresh(animate: true);
        Refresh(animate: false);
    }

    /// <summary>Anlık görüntü ve ölçüm için: <paramref name="group"/>. karttaki <paramref name="value"/> üzerine gelinmiş gibi.</summary>
    public void SimulateHover(int group, object? value) => Groups[group].SimulateHover(value);

    public int GroupCount => Groups.Count;

    protected KoyOptionCardGroup Add(KoyOptionCardGroup group)
    {
        Groups.Add(group);
        return group;
    }

    /// <summary>Herhangi bir grupta üzerine gelinen kart var mı ve hangi grupta.</summary>
    protected (int Index, object? Value) Hover()
    {
        for (var i = 0; i < Groups.Count; i++)
        {
            if (Groups[i].Hovered is { } v)
                return (i, v);
        }

        return (-1, null);
    }

    protected T Shown<T>(int group, T selected) where T : struct =>
        KoyWindowGraphite.Shown(selected, Groups[group].Hovered is T h ? h : null);

    protected abstract void Refresh(bool animate);

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_ready || e.PropertyName is null || !_watched.Contains(e.PropertyName))
            return;
        foreach (var group in Groups)
            group.RefreshSelection();
        Refresh(animate: true);
    }

    public void Dispose()
    {
        Vm.PropertyChanged -= OnVmChanged;
        GC.SuppressFinalize(this);
    }

    /// <summary>Grupları yan yana dizen satır (tasarımdaki ızgara).</summary>
    protected static Grid Columns(params (FrameworkElement Element, double Star)[] cells)
    {
        var grid = new Grid();
        for (var i = 0; i < cells.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cells[i].Star, GridUnitType.Star) });
            if (cells[i].Element is FrameworkElement el)
            {
                el.Margin = new Thickness(i == 0 ? 0 : 4, 0, i == cells.Length - 1 ? 0 : 4, 8);
                Grid.SetColumn(el, i);
                grid.Children.Add(el);
            }
        }

        return grid;
    }

    protected static string Note(string labelKey) =>
        string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Get("GraphitePreviewNote"), Strings.Get(labelKey));
}

/// <summary>Çentik: mini çentik + Biçim, Kapalı arka plan, Boştayken ne gösterilsin.</summary>
public sealed class NotchPageTop : KoyGraphitePageTop
{
    private static readonly (IdleDisplayMode Value, string Key)[] Idle =
    [
        (IdleDisplayMode.ClockAndBattery, "IdleClockBattery"), (IdleDisplayMode.RingClockDay, "IdleRingClockDay"),
        (IdleDisplayMode.ClockOnly, "IdleClockOnly"), (IdleDisplayMode.Nothing, "IdleNone"),
    ];

    private static readonly (NotchCollapsedBackground Value, string Key)[] Backgrounds =
    [
        (NotchCollapsedBackground.Default, "NotchCollapsedBackgroundDefault"),
        (NotchCollapsedBackground.AlbumColor, "NotchCollapsedBackgroundAlbumColor"),
        (NotchCollapsedBackground.Ambient, "NotchCollapsedBackgroundAmbient"),
    ];

    private readonly MiniNotchPreview _preview = new();

    public NotchPageTop(KoyWindowViewModel vm)
        : base(vm, nameof(KoyWindowViewModel.NotchStyle), nameof(KoyWindowViewModel.IdleDisplayMode),
            nameof(KoyWindowViewModel.NotchCollapsedBackground), nameof(KoyWindowViewModel.NotchGraphiteDesign))
    {
        Children.Add(_preview);
        var style = Add(new KoyOptionCardGroup("NotchStyleTitle",
            [
                new(NotchStyleMode.Floating, "NotchStyleFloating", () => GraphiteThumbs.NotchStyle(true)),
                new(NotchStyleMode.Pinned, "NotchStylePinned", () => GraphiteThumbs.NotchStyle(false)),
            ],
            () => Vm.NotchStyle, v => Vm.NotchStyle = (NotchStyleMode)v));
        var bg = Add(new KoyOptionCardGroup("NotchCollapsedBackgroundTitle",
            [.. Backgrounds.Select(b => new OptionCardItem(b.Value, b.Key, () => GraphiteThumbs.Swatch(b.Value switch
            {
                NotchCollapsedBackground.AlbumColor => GraphiteShapes.AlbumSwatch,
                NotchCollapsedBackground.Ambient => GraphiteShapes.AmbientSwatch,
                _ => GraphiteShapes.Raised
            })))],
            () => Vm.NotchCollapsedBackground, v => Vm.NotchCollapsedBackground = (NotchCollapsedBackground)v));
        var idle = Add(new KoyOptionCardGroup("IdleDisplayRowTitle",
            [.. Idle.Select(i => new OptionCardItem(i.Value, i.Key, () => GraphiteThumbs.Idle(KoyGraphitePreview.NotchContent(i.Value))))],
            () => Vm.IdleDisplayMode, v => Vm.IdleDisplayMode = (IdleDisplayMode)v));

        _style = style;
        _styleRow = Columns((style, 1), (bg, 1.35));
        Children.Add(_styleRow);
        Children.Add(Columns((idle, 1)));
        Ready();
    }

    private readonly FrameworkElement _style;
    private readonly Grid _styleRow;

    public MiniNotchPreview Preview => _preview;

    protected override void Refresh(bool animate)
    {
        // 0.3 çentik her zaman yüzen ada (NotchGraphite.EffectiveStyle): Biçim seçimi orada etkisiz, kart gizlenir.
        _style.Visibility = Vm.NotchGraphiteDesign ? Visibility.Collapsed : Visibility.Visible;
        _styleRow.ColumnDefinitions[0].Width = Vm.NotchGraphiteDesign ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Groups[1].Margin = new Thickness(Vm.NotchGraphiteDesign ? 0 : 4, 0, 0, 8);

        var style = NotchGraphite.EffectiveStyle(Shown(0, Vm.NotchStyle), Vm.NotchGraphiteDesign);
        var background = Shown(1, Vm.NotchCollapsedBackground);
        var idle = Shown(2, Vm.IdleDisplayMode);
        var (index, value) = Hover();
        var key = index switch
        {
            0 => style == NotchStyleMode.Floating ? "NotchStyleFloating" : "NotchStylePinned",
            1 => Backgrounds.First(b => b.Value == background).Key,
            _ => Idle.First(i => i.Value == idle).Key,
        };

        _preview.Update(
            KoyGraphitePreview.NotchShape(style, Vm.NotchGraphiteDesign, idle),
            KoyGraphitePreview.NotchContent(idle),
            KoyGraphitePreview.NotchTint(background),
            Note(key),
            hovered: value is not null,
            animate);
    }
}

/// <summary>Dock: mini dock + Dock biçimi, Grup karoları (0.3 dock açıkken), Pencere yaklaşınca (kapsülde), Çalışan göstergesi (bugünkü dock'ta).</summary>
public sealed class DockPageTop : KoyGraphitePageTop
{
    private static readonly (DockProximityMode Value, string Key, string Note)[] Proximity =
    [
        (DockProximityMode.ReserveSpace, "ProxReserve", "ProxReserveDesc"),
        (DockProximityMode.DockDown, "ProxDockDown", "ProxDockDownDesc"),
        (DockProximityMode.Dodge, "ProxDodge", "ProxDodgeDesc"),
        (DockProximityMode.AlwaysHidden, "ProxAlwaysHidden", "ProxAlwaysHiddenDesc"),
        (DockProximityMode.AlwaysFloating, "ProxAlwaysFloating", "ProxAlwaysFloatingDesc"),
    ];

    private static readonly (DockIndicatorStyle Value, string Key)[] Indicators =
        [(DockIndicatorStyle.Dot, "IndicatorDot"), (DockIndicatorStyle.Line, "IndicatorLine"), (DockIndicatorStyle.Highlight, "IndicatorHighlight")];

    private readonly MiniDockPreview _preview = new();
    private readonly FrameworkElement _tiles;
    private readonly FrameworkElement _proximity;
    private readonly FrameworkElement _indicator;
    private readonly Grid _styleRow;

    public DockPageTop(KoyWindowViewModel vm)
        : base(vm, nameof(KoyWindowViewModel.DockStyle), nameof(KoyWindowViewModel.DockGraphiteDesign), nameof(KoyWindowViewModel.DockGraphiteTiles),
            nameof(KoyWindowViewModel.DockProximity), nameof(KoyWindowViewModel.DockIndicatorStyle), nameof(KoyWindowViewModel.DockEdge))
    {
        Children.Add(_preview);
        var style = Add(new KoyOptionCardGroup("DockStyleTitle",
            [
                new(DockStyleMode.FloatingCapsule, "StyleCapsule", () => GraphiteThumbs.DockStyle(false)),
                new(DockStyleMode.FullWidth, "StyleFullWidth", () => GraphiteThumbs.DockStyle(true)),
            ],
            () => Vm.DockStyle, v => Vm.DockStyle = (DockStyleMode)v));
        var tiles = Add(new KoyOptionCardGroup("DockGraphiteTilesTitle",
            [new(true, "GraphiteTilesOn", () => GraphiteThumbs.Tiles(true)), new(false, "GraphiteTilesOff", () => GraphiteThumbs.Tiles(false))],
            () => Vm.DockGraphiteTiles, v => Vm.DockGraphiteTiles = (bool)v));
        var proximity = Add(new KoyOptionCardGroup("DockProximityTitle",
            [.. Proximity.Select(p => new OptionCardItem(p.Value, p.Key, () => GraphiteThumbs.Proximity(KoyGraphitePreview.DockScene(DockStyleMode.FloatingCapsule, p.Value))))],
            () => Vm.DockProximity, v => Vm.DockProximity = (DockProximityMode)v));
        var indicator = Add(new KoyOptionCardGroup("IndicatorStyleTitle",
            [.. Indicators.Select(i => new OptionCardItem(i.Value, i.Key, () => GraphiteThumbs.Indicator(i.Value)))],
            () => Vm.DockIndicatorStyle, v => Vm.DockIndicatorStyle = (DockIndicatorStyle)v));

        _tiles = tiles;
        _proximity = proximity;
        _indicator = indicator;
        _styleRow = Columns((style, 1), (tiles, 1));
        Children.Add(_styleRow);
        Children.Add(Columns((proximity, 1)));
        Children.Add(Columns((indicator, 1)));
        Ready();
    }

    public MiniDockPreview Preview => _preview;

    protected override void Refresh(bool animate)
    {
        var style = Shown(0, Vm.DockStyle);
        var tiles = Groups[1].Hovered is bool h ? h : Vm.DockGraphiteTiles;
        var proximity = Shown(2, Vm.DockProximity);
        var indicator = Shown(3, Vm.DockIndicatorStyle);
        // Grup karoları yalnız 0.3 dock'ta, "Pencere yaklaşınca" yalnız kapsülde geçerli (DockSettingsMatrix).
        _tiles.Visibility = Vm.DockGraphiteDesign ? Visibility.Visible : Visibility.Collapsed;
        _styleRow.ColumnDefinitions[1].Width = Vm.DockGraphiteDesign ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Groups[0].Margin = new Thickness(0, 0, Vm.DockGraphiteDesign ? 4 : 0, 8);
        _proximity.Visibility = Vm.DockStyle == DockStyleMode.FullWidth ? Visibility.Collapsed : Visibility.Visible;
        // Grafit kendi göstergesini çizer (nokta → çizgi); seçim yalnız bugünkü dock'ta etkili.
        _indicator.Visibility = DockSettingsMatrix.IsApplicable(nameof(Koy.Core.Settings.DockSettings.IndicatorStyle), Vm.DockScope)
            ? Visibility.Visible : Visibility.Collapsed;

        var scene = KoyGraphitePreview.DockScene(style, proximity);
        var (index, value) = Hover();
        var note = index switch
        {
            0 => style == DockStyleMode.FullWidth ? "DockStyleFullDesc" : "DockStyleCapsuleDesc",
            1 => tiles ? "GraphiteTilesOn" : "GraphiteTilesOff",
            3 => Indicators.First(i => i.Value == indicator).Key,
            _ => scene.FullWidth ? "DockStyleFullDesc" : Proximity.First(p => p.Value == proximity).Note,
        };
        _preview.Update(scene, tiles && Vm.DockGraphiteDesign, indicator, Strings.Get(note), hovered: value is not null, animate);
    }
}

/// <summary>Görünüm: mini masaüstü + Tema, Malzeme, Köşe yuvarlaklığı.</summary>
public sealed class AppearancePageTop : KoyGraphitePageTop
{
    private static readonly (AppTheme Value, string Key)[] Themes =
        [(AppTheme.System, "ThemeSystem"), (AppTheme.Dark, "ThemeDark"), (AppTheme.Light, "ThemeLight")];

    private static readonly (MaterialLevel Value, string Key)[] Materials =
        [(MaterialLevel.Solid, "MaterialSolid"), (MaterialLevel.Frosted, "MaterialFrosted"), (MaterialLevel.Glass, "MaterialGlass")];

    private static readonly (CornerStyle Value, string Key)[] Corners =
        [(CornerStyle.Sharp, "CornerSharp"), (CornerStyle.Standard, "CornerStandard"), (CornerStyle.Round, "CornerRound")];

    private readonly MiniDesktopPreview _preview = new();
    private string? _hoveredAccent;

    public AppearancePageTop(KoyWindowViewModel vm)
        : base(vm, nameof(KoyWindowViewModel.Theme), nameof(KoyWindowViewModel.Material), nameof(KoyWindowViewModel.CornerRadius))
    {
        Children.Add(_preview);
        var theme = Add(new KoyOptionCardGroup("ThemeTitle",
            [.. Themes.Select(t => new OptionCardItem(t.Value, t.Key, () => GraphiteThumbs.Theme(t.Value)))],
            () => Vm.Theme, v => Vm.Theme = (AppTheme)v));
        var material = Add(new KoyOptionCardGroup("MaterialTitle",
            [.. Materials.Select(m => new OptionCardItem(m.Value, m.Key, () => GraphiteThumbs.Material(m.Value)))],
            () => Vm.Material, v => Vm.Material = (MaterialLevel)v));
        var corner = Add(new KoyOptionCardGroup("CornerRadiusTitle",
            [.. Corners.Select(c => new OptionCardItem(c.Value, c.Key, () => GraphiteThumbs.Corner(c.Value)))],
            () => CornerSetting.Resolve(Vm.CornerRadius), v => Vm.CornerRadius = CornerSetting.ToStored((CornerStyle)v)));

        Children.Add(Columns((theme, 1), (material, 1)));
        Children.Add(Columns((corner, 1)));
        Children.Add(new KoyGraphiteAppearanceCard(vm, hex =>
        {
            _hoveredAccent = hex;
            Refresh(animate: false);
        }));
        Ready();
    }

    public MiniDesktopPreview Preview => _preview;

    protected override void Refresh(bool animate)
    {
        var theme = Shown(0, Vm.Theme);
        var material = Shown(1, Vm.Material);
        var corner = Shown(2, CornerSetting.Resolve(Vm.CornerRadius));
        var look = KoyGraphitePreview.DesktopLook(theme, !ThemeManager.SystemUsesLightTheme(), material, corner, KoyGraphiteResources.UsesDepth);
        var note = string.Join(" · ",
            Strings.Get(Themes.First(t => t.Value == theme).Key),
            Strings.Get(Materials.First(m => m.Value == material).Key),
            Strings.Get(Corners.First(c => c.Value == corner).Key));
        _preview.Update(look, note, hovered: Hover().Value is not null || _hoveredAccent is not null, animate, _hoveredAccent);
    }
}
