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
/// (<see cref="KoyWindowGraphite.Shown{T}"/>).
/// Pencere kurulurken bir kez oluşturulur; Dispose ViewModel aboneliğini çözer.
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
            nameof(KoyWindowViewModel.NotchCollapsedBackground))
    {
        Children.Add(_preview);
        var style = Add(new KoyOptionCardGroup("NotchStyleTitle", nameof(KoyWindowViewModel.NotchStyle),
            [
                new(NotchStyleMode.Floating, "NotchStyleFloating", () => GraphiteThumbs.NotchStyle(true)),
                new(NotchStyleMode.Pinned, "NotchStylePinned", () => GraphiteThumbs.NotchStyle(false)),
            ],
            () => Vm.NotchStyle, v => Vm.NotchStyle = (NotchStyleMode)v));
        var bg = Add(new KoyOptionCardGroup("NotchCollapsedBackgroundTitle", nameof(KoyWindowViewModel.NotchCollapsedBackground),
            [.. Backgrounds.Select(b => new OptionCardItem(b.Value, b.Key, () => GraphiteThumbs.Swatch(b.Value switch
            {
                NotchCollapsedBackground.AlbumColor => GraphiteShapes.AlbumSwatch,
                NotchCollapsedBackground.Ambient => GraphiteShapes.AmbientSwatch,
                _ => GraphiteShapes.Raised
            })))],
            () => Vm.NotchCollapsedBackground, v => Vm.NotchCollapsedBackground = (NotchCollapsedBackground)v));
        var idle = Add(new KoyOptionCardGroup("IdleDisplayRowTitle", nameof(KoyWindowViewModel.IdleDisplayMode),
            [.. Idle.Select(i => new OptionCardItem(i.Value, i.Key, () => GraphiteThumbs.Idle(KoyGraphitePreview.NotchContent(i.Value))))],
            () => Vm.IdleDisplayMode, v => Vm.IdleDisplayMode = (IdleDisplayMode)v));

        Children.Add(Columns((style, 1), (bg, 1.35)));
        Children.Add(Columns((idle, 1)));
        Ready();
    }

    public MiniNotchPreview Preview => _preview;

    protected override void Refresh(bool animate)
    {
        var style = Shown(0, Vm.NotchStyle);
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
            KoyGraphitePreview.NotchShape(style, idle),
            KoyGraphitePreview.NotchContent(idle),
            KoyGraphitePreview.NotchTint(background),
            Note(key),
            hovered: value is not null,
            animate);
    }
}

/// <summary>Dock: mini dock + Dock biçimi, Pencere yaklaşınca (kapsülde).</summary>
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

    private readonly MiniDockPreview _preview = new();
    private readonly FrameworkElement _proximity;

    public DockPageTop(KoyWindowViewModel vm)
        : base(vm, nameof(KoyWindowViewModel.DockStyle), nameof(KoyWindowViewModel.DockGraphiteTiles),
            nameof(KoyWindowViewModel.DockProximity), nameof(KoyWindowViewModel.DockEdge))
    {
        Children.Add(_preview);
        var style = Add(new KoyOptionCardGroup("DockStyleTitle", nameof(KoyWindowViewModel.DockStyle),
            [
                new(DockStyleMode.FloatingCapsule, "StyleCapsule", () => GraphiteThumbs.DockStyle(false)),
                new(DockStyleMode.FullWidth, "StyleFullWidth", () => GraphiteThumbs.DockStyle(true)),
            ],
            () => Vm.DockStyle, v => Vm.DockStyle = (DockStyleMode)v));
        var proximity = Add(new KoyOptionCardGroup("DockProximityTitle", nameof(KoyWindowViewModel.DockProximity),
            [.. Proximity.Select(p => new OptionCardItem(p.Value, p.Key, () => GraphiteThumbs.Proximity(KoyGraphitePreview.DockScene(DockStyleMode.FloatingCapsule, p.Value))))],
            () => Vm.DockProximity, v => Vm.DockProximity = (DockProximityMode)v));

        Children.Add(Columns((style, 1)));
        _proximity = Columns((proximity, 1));
        Children.Add(_proximity);
        Ready();
    }

    public MiniDockPreview Preview => _preview;

    protected override void Refresh(bool animate)
    {
        var style = Shown(0, Vm.DockStyle);
        var proximity = Shown(1, Vm.DockProximity);
        var graphite = DockGraphite.Applies(Vm.DockScope);
        _proximity.Visibility = Vm.DockStyle == DockStyleMode.FullWidth ? Visibility.Collapsed : Visibility.Visible;

        var scene = KoyGraphitePreview.DockScene(style, proximity);
        var (index, value) = Hover();
        var note = index switch
        {
            0 => style == DockStyleMode.FullWidth ? "DockStyleFullDesc" : "DockStyleCapsuleDesc",
            _ => scene.FullWidth ? "DockStyleFullDesc" : Proximity.First(p => p.Value == proximity).Note,
        };
        _preview.Update(scene, Vm.DockGraphiteTiles && graphite, Strings.Get(note), hovered: value is not null, animate);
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

    public AppearancePageTop(KoyWindowViewModel vm)
        : base(vm, nameof(KoyWindowViewModel.Theme), nameof(KoyWindowViewModel.Material), nameof(KoyWindowViewModel.CornerRadius))
    {
        Children.Add(_preview);
        var theme = Add(new KoyOptionCardGroup("ThemeTitle", nameof(KoyWindowViewModel.Theme),
            [.. Themes.Select(t => new OptionCardItem(t.Value, t.Key, () => GraphiteThumbs.Theme(t.Value)))],
            () => Vm.Theme, v => Vm.Theme = (AppTheme)v));
        var material = Add(new KoyOptionCardGroup("MaterialTitle", nameof(KoyWindowViewModel.Material),
            [.. Materials.Select(m => new OptionCardItem(m.Value, m.Key, () => GraphiteThumbs.Material(m.Value)))],
            () => Vm.Material, v => Vm.Material = (MaterialLevel)v));
        Children.Add(Columns((theme, 1), (material, 1)));
        Ready();
    }

    public MiniDesktopPreview Preview => _preview;

    protected override void Refresh(bool animate)
    {
        var theme = Shown(0, Vm.Theme);
        var material = Shown(1, Vm.Material);
        var corner = CornerSetting.Resolve(Vm.CornerRadius);
        var look = KoyGraphitePreview.DesktopLook(theme, !ThemeManager.SystemUsesLightTheme(), material, corner, KoyGraphiteResources.UsesDepth);
        var note = string.Join(" · ",
            Strings.Get(Themes.First(t => t.Value == theme).Key),
            Strings.Get(Materials.First(m => m.Value == material).Key),
            Strings.Get(Corners.First(c => c.Value == corner).Key));
        _preview.Update(look, note, hovered: Hover().Value is not null, animate);
    }
}
