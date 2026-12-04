using System.Windows;
using System.Windows.Controls;
using Koy.Core.Diagnostics;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Koy.Core.Display;
using Koy.Core.Dock;
using Koy.Platform.Shell;

namespace Koy.App.Features.Dock;

public partial class DockWindow : Window
{
    public DockViewModel? ViewModel => DataContext as DockViewModel;
    private bool _isRenderingHooked;
    private TimeSpan _lastRenderTime;
    private double _pendingDt;
    private DisplayMonitor? _targetMonitor;

    public DisplayMonitor? TargetMonitor => _targetMonitor;
    public nint Handle => new WindowInteropHelper(this).Handle;
    public bool IsVertical => ViewModel?.IsVertical == true;
    public double ActualThickness => IsVertical ? ActualWidth : ActualHeight;

    /// <summary>
    /// Çalışma alanından ayrılacak kalınlık (kenar boşluğu hariç): Tam genişlik için FullWidthHeightDip (48; Grafit 44), Yer
    /// ayır kapsülü için SnappedHeightDip (46; Grafit ada 60); diğer kiplerde pencerenin kendi ölçüsü.
    /// DIP olarak döner; kenar boşluğu (EdgeOffsetDip) ve piksele çevirme tek kuralla AppBarMath.ReservedPixels'te toplanır
    /// (pencere yerleşimiyle aynı yuvarlama).
    /// </summary>
    public double ReservedHeight
    {
        get
        {
            if (ViewModel?.IsFullWidthMode == true)
                return ViewModel.Graphite.FullWidthHeightDip;
            if (ViewModel?.EffectiveProximity == DockProximityMode.ReserveSpace)
                return ViewModel.Graphite.SnappedHeightDip;
            if (IsVertical)
                return ActualWidth > 0 ? ActualWidth : 70;
            return ActualHeight > 0 ? ActualHeight : 70;
        }
    }

    public uint WmShellHook { get; set; }
    public Action<nint, nint>? ShellHookHandler { get; set; }
    public Action? DisplayChangeHandler { get; set; }

    /// <summary>AppBar bildirimi (ABN_POSCHANGED): Gezgin ya da başka bir çubuk çalışma alanını yeniden düzenledi.</summary>
    public Action? AppBarPosChangedHandler { get; set; }

    public DockWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        SizeChanged += OnSizeChanged;
        // Image.DpiChanged aynı yönlendirilmiş olayı (Window.DpiChangedEvent) kabarcıkla buraya taşır: yeni şablondaki her
        // resim ilk ölçümünde atar (1→1). Yalnız pencerenin kendi DPI değişimine yerleş; yoksa düzen geçişinin ortasında
        // SetWindowPos çağrılır, WM_SIZE düzenin içinde kaybolur ve tam genişliğe geçen pencerenin düzeni kapsül boyunda kalır.
        DpiChanged += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, this))
                Reposition(_targetMonitor);
        };
        PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Right)
            {
                DockContextMenuManager.CloseActive();
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                DockContextMenuManager.CloseActive();
                ViewModel?.ClosePreviewNow();
            }
        };
    }

    private void OnWindowContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (ContextMenu is not { } menu)
            return;

        ViewModel?.RefreshCanAddBattery();
        e.Handled = true;
        DockContextMenuManager.Open(menu, this);
    }

    private const int WmDisplayChange = 0x007E;
    private const int WmAppBarCallback = 0x0400 + 100;   // AppBarService.Register'daki uCallbackMessage (WM_USER + 100)
    private const int AbnPosChanged = 0x0001;

    protected override void OnSourceInitialized(EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        WindowStyles.ApplyToolWindowAndNoActivate(hwnd);

        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);

        // Önce hedef ekrana yerleş, sonra SourceInitialized abonelerini çalıştır: AppBar kaydı pencerenin
        // bulunduğu monitöre göre yapılır, yanlış ekranda yer ayrılmasın.
        Reposition(_targetMonitor);
        base.OnSourceInitialized(e);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        // WndProc'tan sızan istisna süreci düşürür; logla ve yut.
        try
        {
            if (msg == WmDisplayChange)
            {
                DisplayChangeHandler?.Invoke();
                Reposition(_targetMonitor);
            }
            else if (msg == WmAppBarCallback && wParam == AbnPosChanged)
            {
                AppBarPosChangedHandler?.Invoke();
            }
            else if (WmShellHook != 0 && msg == WmShellHook)
            {
                ShellHookHandler?.Invoke(wParam, lParam);
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write("DockWindow.WndProc", ex);
        }
        return 0;
    }

    /// <summary>
    /// Pencereyi yeniden oluşturmadan ViewModel'i değiştirir (ayar değişimi). Pencere tutamacı aynı kaldığı için AppBar
    /// kaydı ve çalışma alanı bozulmaz.
    /// </summary>
    public void SetViewModel(DockViewModel viewModel)
    {
        if (ViewModel is { } old)
        {
            old.AnimationNeeded -= OnAnimationNeeded;
            old.AnimationStopped -= OnAnimationStopped;
            old.RequestReposition -= OnRequestReposition;
        }

        StopRendering();
        DataContext = viewModel;
        ApplyGraphite(viewModel);
        ApplyTaskbarTheme(viewModel);
        viewModel.AnimationNeeded += OnAnimationNeeded;
        viewModel.AnimationStopped += OnAnimationStopped;
        viewModel.RequestReposition += OnRequestReposition;
        viewModel.SetMonitor(_targetMonitor);
        var contentDimension = viewModel.IsVertical ? ActualHeight : ActualWidth;
        viewModel.EvaluatePosition(contentDimension);
        Reposition(_targetMonitor);
    }

    /// <summary>
    /// Tam genişlik (Windows görev çubuğu düzeni) sistem temasına uyar: pencere kaynaklarında KoyDock* adları KoyTaskbar* fırçalarıyla
    /// gölgelenir, içerideki bütün DynamicResource kullanımları (metin, simge, ayırıcı) açık temada açık yüzeye uygun renge döner.
    /// Kapsülde gölge yoktur; KoyDock* her temada koyu kalır. Tema değişince (ThemeManager.Applied) yenilenir.
    /// </summary>
    private void ApplyTaskbarTheme(DockViewModel? viewModel = null)
    {
        viewModel ??= ViewModel;
        TaskbarThemeResources.Apply(Resources, viewModel?.Taskbar.IsActive == true);
        // Grafit renkleri tema gölgelemesinden sonra: Grafit çizilmezken (dikey tam genişlik) yazılanlar silinir.
        DockGraphiteResources.Apply(Resources, viewModel?.Graphite.IsEnabled == true, viewModel?.Graphite.UsesTiles ?? true);
    }

    private DockGraphiteIsland? _graphiteIsland;
    private DockGraphiteBar? _graphiteBar;
    private System.Windows.Controls.Primitives.Popup? _graphiteLabel;

    /// <summary>
    /// 0.3 Grafit görünümleri yalnız Grafit çizilirken oluşturulur (dikey tam genişlikte pencerede hiç yoktur). Kenar ya da
    /// stil dikey tam genişliğe dönerse (ViewModel yeniden kurulur) kaldırılır.
    /// </summary>
    private void ApplyGraphite(DockViewModel? viewModel)
    {
        if (viewModel?.Graphite.IsEnabled != true)
        {
            if (_graphiteIsland is not null)
                DockBody.Children.Remove(_graphiteIsland);
            if (_graphiteBar is not null)
                DockBody.Children.Remove(_graphiteBar);
            if (_graphiteLabel is not null)
            {
                _graphiteLabel.IsOpen = false;
                DockBody.Children.Remove(_graphiteLabel);
            }
            _graphiteIsland = null;
            _graphiteBar = null;
            _graphiteLabel = null;
            return;
        }

        if (_graphiteIsland is null)
        {
            _graphiteIsland = new DockGraphiteIsland();
            _graphiteIsland.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Graphite.ShowIsland") { Converter = DockConverters.BoolToVisibilityConverter });
            DockBody.Children.Add(_graphiteIsland);
        }

        if (_graphiteBar is null)
        {
            _graphiteBar = new DockGraphiteBar();
            _graphiteBar.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Graphite.ShowBar") { Converter = DockConverters.BoolToVisibilityConverter });
            DockBody.Children.Add(_graphiteBar);
        }

        if (_graphiteLabel is null)
        {
            _graphiteLabel = DockGraphiteLabel.Create(this);
            DockBody.Children.Add(_graphiteLabel);
        }
    }

    private void OnThemeApplied() => ApplyTaskbarTheme();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Koy.App.Resources.ThemeManager.Applied += OnThemeApplied;
        Closed += (_, _) => Koy.App.Resources.ThemeManager.Applied -= OnThemeApplied;
        if (ViewModel is not null)
        {
            ViewModel.AnimationNeeded += OnAnimationNeeded;
            ViewModel.AnimationStopped += OnAnimationStopped;
            ViewModel.RequestReposition += OnRequestReposition;
            ViewModel.SetMonitor(_targetMonitor);
            // Dikey tam genişlikte ilk açılış bugünkü gibi (renk gölgelemesi yalnız SetViewModel ve tema değişiminde).
            if (ViewModel.Graphite.IsEnabled)
            {
                ApplyGraphite(ViewModel);
                ApplyTaskbarTheme(ViewModel);
            }
        }

        Reposition(_targetMonitor);
    }

    private void OnRequestReposition()
    {
        Reposition(_targetMonitor);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var contentDimension = ViewModel?.IsVertical == true ? ActualHeight : ActualWidth;
        ViewModel?.EvaluatePosition(contentDimension);
        Reposition(_targetMonitor);
    }

    public void SetTargetMonitor(DisplayMonitor? monitor)
    {
        _targetMonitor = monitor;
        ViewModel?.SetMonitor(monitor);
        Reposition(monitor);
    }

    public void Reposition(DisplayMonitor? targetMonitor = null)
    {
        _targetMonitor = targetMonitor ?? _targetMonitor;

        var hwnd = Handle;
        var edge = ViewModel?.Edge ?? DockEdge.Bottom;
        var isVertical = ViewModel?.IsVertical == true;
        var edgeOffset = ViewModel?.EdgeOffsetDip ?? 0.0;
        var capsuleMargin = (ViewModel?.IsSnapped == true) ? edgeOffset : (DockPositionResolver.FloatingBottomMarginDip + edgeOffset);
        var lengthDip = isVertical ? ActualHeight : ActualWidth;
        var thicknessDip = isVertical ? ActualWidth : ActualHeight;
        // Tam genişlik kalınlığı: bugün 48, Grafit önizlemesinde 44 DIP.
        var barHeight = ViewModel?.Graphite.FullWidthHeightDip ?? DockPositionResolver.FullWidthHeightDip;

        if (hwnd != 0 && _targetMonitor is { PixelWidth: > 100 } monitor)
        {
            // Pencere oluşmuşsa konum hedef ekranın kendi ölçeğiyle pikselde verilir (karışık DPI'da DIP Left/Top yanıltır).
            // Pencere başka DPI'lı ekrandaysa önce yalnız taşınır; DpiChanged gelince tam yerleşir (boyut iki kez ölçeklenmesin).
            var sameDpi = Math.Abs(VisualTreeHelper.GetDpi(this).DpiScaleX - monitor.DpiScaleX) < 0.01;
            if (ViewModel?.IsFullWidthMode == true)
            {
                SizeToContent = SizeToContent.Manual;
                WindowStyles.SetBounds(hwnd, WindowPlacementMath.EdgeBar(monitor, edge, barHeight, ViewModel?.LengthPercent ?? 100, edgeOffset), resize: sameDpi);
            }
            else
            {
                SizeToContent = SizeToContent.WidthAndHeight;
                WindowStyles.SetBounds(hwnd, WindowPlacementMath.EdgeCapsule(monitor, edge, lengthDip, thicknessDip, capsuleMargin), resize: false);
            }
            return;
        }

        if (ViewModel?.IsFullWidthMode == true)
        {
            SizeToContent = SizeToContent.Manual;
            var screenWidth = _targetMonitor?.WidthDip ?? SystemParameters.PrimaryScreenWidth;
            var screenHeight = _targetMonitor?.HeightDip ?? SystemParameters.PrimaryScreenHeight;
            var screenLeft = _targetMonitor?.LeftDip ?? 0.0;
            var screenTop = _targetMonitor?.TopDip ?? 0.0;
            var lengthFraction = DockLayoutLimits.ClampLengthPercent(ViewModel?.LengthPercent ?? 100) / 100.0;

            if (edge is DockEdge.Bottom or DockEdge.Top)
            {
                var width = screenWidth * lengthFraction;
                var left = screenLeft + (screenWidth - width) / 2.0;
                var top = edge == DockEdge.Bottom
                    ? screenTop + screenHeight - barHeight - edgeOffset
                    : screenTop + edgeOffset;
                Width = width;
                Height = barHeight;
                Left = left;
                Top = top;
            }
            else
            {
                var height = screenHeight * lengthFraction;
                var top = screenTop + (screenHeight - height) / 2.0;
                var left = edge == DockEdge.Left
                    ? screenLeft + edgeOffset
                    : screenLeft + screenWidth - barHeight - edgeOffset;
                Width = barHeight;
                Height = height;
                Left = left;
                Top = top;
            }
            return;
        }

        SizeToContent = SizeToContent.WidthAndHeight;

        var monLeft = _targetMonitor?.LeftDip ?? 0.0;
        var monTop = _targetMonitor?.TopDip ?? 0.0;
        var monWidth = (_targetMonitor is not null && _targetMonitor.WidthDip > 100) ? _targetMonitor.WidthDip : SystemParameters.PrimaryScreenWidth;
        var monHeight = (_targetMonitor is not null && _targetMonitor.HeightDip > 100) ? _targetMonitor.HeightDip : SystemParameters.PrimaryScreenHeight;

        switch (edge)
        {
            case DockEdge.Top:
                Left = Math.Max(monLeft, monLeft + (monWidth - ActualWidth) / 2);
                Top = Math.Max(monTop, monTop + capsuleMargin);
                break;
            case DockEdge.Left:
                Left = Math.Max(monLeft, monLeft + capsuleMargin);
                Top = Math.Max(monTop, monTop + (monHeight - ActualHeight) / 2);
                break;
            case DockEdge.Right:
                Left = Math.Max(monLeft, monLeft + monWidth - ActualWidth - capsuleMargin);
                Top = Math.Max(monTop, monTop + (monHeight - ActualHeight) / 2);
                break;
            case DockEdge.Bottom:
            default:
                Left = Math.Max(monLeft, monLeft + (monWidth - ActualWidth) / 2);
                Top = Math.Max(monTop, monTop + monHeight - ActualHeight - capsuleMargin);
                break;
        }
    }

    private void OnAnimationNeeded(object? sender, EventArgs e)
    {
        StartRendering();
    }

    private void OnAnimationStopped(object? sender, EventArgs e)
    {
        StopRendering();
    }

    private void StartRendering()
    {
        if (_isRenderingHooked)
            return;

        _isRenderingHooked = true;
        _lastRenderTime = TimeSpan.Zero;
        _pendingDt = 0;
        CompositionTarget.Rendering += OnRendering;
    }

    private void StopRendering()
    {
        if (!_isRenderingHooked)
            return;

        _isRenderingHooked = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (e is not RenderingEventArgs args)
            return;

        if (_lastRenderTime == TimeSpan.Zero)
        {
            _lastRenderTime = args.RenderingTime;
            return;
        }

        var dt = (args.RenderingTime - _lastRenderTime).TotalSeconds;
        _lastRenderTime = args.RenderingTime;

        if (dt <= 0 || dt > 0.1)
            dt = 0.016;

        // Grafit: en çok 60 kare/sn (yazılımla çizimde maliyet kare sayısıyla orantılı; 144 Hz ekranda %25 bütçesi).
        if (ViewModel?.Graphite.IsEnabled == true)
        {
            _pendingDt += dt;
            if (_pendingDt < DockGraphite.MinFrameInterval)
                return;
            dt = Math.Min(_pendingDt, 0.1);
            _pendingDt = 0;
        }

        ViewModel?.UpdateSprings(dt);
    }

    private void OnSingleThumbnailClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel?.PreviewItem?.SingleWindow is not null)
        {
            ViewModel.PreviewItem.ActivateSpecificWindowCommand.Execute(ViewModel.PreviewItem.SingleWindow.Handle);
            ViewModel.ClosePreviewNow();
        }
    }

    private void OnGroupedThumbnailClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DockWindowEntry entry } && ViewModel?.PreviewItem is not null)
        {
            ViewModel.PreviewItem.ActivateSpecificWindowCommand.Execute(entry.Handle);
            ViewModel.ClosePreviewNow();
        }
    }

    private void OnSingleThumbnailMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle)
        {
            return;
        }

        if (ViewModel?.PreviewItem?.SingleWindow is { } window)
        {
            ViewModel.PreviewItem.CloseSpecificWindowCommand.Execute(window.Handle);
            ViewModel.ClosePreviewNow();
            e.Handled = true;
        }
    }

    private void OnGroupedThumbnailMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle)
        {
            return;
        }

        if (sender is FrameworkElement { DataContext: DockWindowEntry entry } && ViewModel?.PreviewItem is not null)
        {
            ViewModel.PreviewItem.CloseSpecificWindowCommand.Execute(entry.Handle);
            ViewModel.ClosePreviewNow();
            e.Handled = true;
        }
    }

    private void OnPopupMouseEnter(object sender, MouseEventArgs e)
    {
        ViewModel?.OnPopupMouseEnter();
    }

    private void OnPopupMouseLeave(object sender, MouseEventArgs e)
    {
        ViewModel?.OnPopupMouseLeave();
    }

    private void OnDodgeHandleMouseEnter(object sender, MouseEventArgs e)
    {
        ViewModel?.SetMouseAtBottom(true);
    }

    private void OnDodgeHandleMouseLeave(object sender, MouseEventArgs e)
    {
        ViewModel?.SetMouseAtBottom(false);
    }

    private void OnWindowMouseEnter(object sender, MouseEventArgs e)
    {
        ViewModel?.SetMouseOverDock(true);
    }

    private void OnWindowMouseLeave(object sender, MouseEventArgs e)
    {
        ViewModel?.SetMouseOverDock(false);
    }

    protected override void OnClosed(EventArgs e)
    {
        StopRendering();
        if (ViewModel is not null)
        {
            ViewModel.AnimationNeeded -= OnAnimationNeeded;
            ViewModel.AnimationStopped -= OnAnimationStopped;
            ViewModel.RequestReposition -= OnRequestReposition;
        }
        base.OnClosed(e);
    }
}
