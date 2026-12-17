using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Koy.App.Resources;
using Koy.Core.Animation;
using Koy.Core.Appearance;
using Koy.Core.Dock;

namespace Koy.App.Features.Dock.Folder;

/// <summary>
/// Dock klasörünün içine tıklandığında açılan kayan cam panel.
/// Yay fiziğiyle açılır/kapanır; dışarı tıklamada veya Esc tuşunda kapanır.
/// Başlık metnine tıklanarak doğrudan isim değiştirilebilir.
/// </summary>
public partial class FolderPanel : UserControl
{
    private const double ShiftDip = 8.0;
    private const double ScaleFrom = 0.96;

    public static readonly DependencyProperty PlacementTargetProperty =
        DependencyProperty.Register(
            nameof(PlacementTarget),
            typeof(UIElement),
            typeof(FolderPanel),
            new PropertyMetadata(null));

    public UIElement? PlacementTarget
    {
        get => (UIElement?)GetValue(PlacementTargetProperty);
        set => SetValue(PlacementTargetProperty, value);
    }

    /// <summary>UiSnapshots için görsel kutu gövdesi erişimi.</summary>
    public Border PanelBody => PopupBody;
    public ItemsControl AppsList => AppsItemsControl;

    /// <summary>UiSnapshots için bağımsız görsel gövde üretir (Popup'tan ayırır).</summary>
    public Border DetachBodyForSnapshot()
    {
        FolderPopup.Child = null;
        if (ViewModel is not null)
            AppsItemsControl.ItemsSource = ViewModel.Items;
        return PopupBody;
    }

    private DockFolderViewModel? _subscribed;
    private readonly Spring _spring = new(0) { Stiffness = 520, Damping = 38 };
    private bool _renderHooked;
    private TimeSpan _lastRender = TimeSpan.MinValue;
    private bool _closing;
    private bool _isEditing;

    private Point _appDragStart;
    private DockItemViewModel? _draggedItem;

    public FolderPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Subscribe();
        IsVisibleChanged += (_, _) => SyncPopup();
        FolderPopup.Opened += OnPopupOpened;
        FolderPopup.Closed += OnPopupClosed;
        Unloaded += (_, _) => StopAll();
    }

    private DockFolderViewModel? ViewModel => DataContext as DockFolderViewModel;

    private void Subscribe()
    {
        if (_subscribed is not null)
        {
            _subscribed.PropertyChanged -= OnViewModelPropertyChanged;
            StopAll();
        }

        _subscribed = ViewModel;
        if (_subscribed is not null)
            _subscribed.PropertyChanged += OnViewModelPropertyChanged;

        SyncPopup();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DockFolderViewModel.IsFolderPanelOpen))
        {
            SyncPopup();
        }
        else if (e.PropertyName == nameof(DockFolderViewModel.IsEditingTitle))
        {
            if (FolderPopup.IsOpen && IsVisible && ViewModel?.IsEditingTitle == true && !_isEditing)
                StartEdit();
            else if (ViewModel?.IsEditingTitle == false && _isEditing)
                FinishEdit(save: false);
        }
    }

    private void SyncPopup()
    {
        var wantOpen = IsVisible && ViewModel?.IsFolderPanelOpen == true;
        if (wantOpen)
            Open();
        else
            Close();
    }

    private bool AnimationsEnabled => Motion.EnabledFor(MotionPolicy.MotionKind.FolderPanel) && ViewModel?.OwnerViewModel?.ReduceMotion != true;

    private void Open()
    {
        if (_closing)
        {
            PopupBody.IsHitTestVisible = true;
            StartInput();
        }
        _closing = false;
        var edge = ViewModel?.OwnerViewModel?.Edge ?? DockEdge.Bottom;
        switch (edge)
        {
            case DockEdge.Top:
                FolderPopup.Placement = PlacementMode.Bottom;
                FolderPopup.VerticalOffset = 8;
                FolderPopup.HorizontalOffset = 0;
                PopupBody.RenderTransformOrigin = new Point(0.5, 0);
                break;
            case DockEdge.Left:
                FolderPopup.Placement = PlacementMode.Right;
                FolderPopup.HorizontalOffset = 8;
                FolderPopup.VerticalOffset = 0;
                PopupBody.RenderTransformOrigin = new Point(0, 0.5);
                break;
            case DockEdge.Right:
                FolderPopup.Placement = PlacementMode.Left;
                FolderPopup.HorizontalOffset = -8;
                FolderPopup.VerticalOffset = 0;
                PopupBody.RenderTransformOrigin = new Point(1, 0.5);
                break;
            case DockEdge.Bottom:
            default:
                FolderPopup.Placement = PlacementMode.Top;
                FolderPopup.VerticalOffset = -8;
                FolderPopup.HorizontalOffset = 0;
                PopupBody.RenderTransformOrigin = new Point(0.5, 1);
                break;
        }

        if (!FolderPopup.IsOpen)
        {
            ApplyVisual(AnimationsEnabled ? 0 : 1);
            _spring.SnapTo(AnimationsEnabled ? 0 : 1);
            PopupBody.IsHitTestVisible = true;
            FolderPopup.IsOpen = true;
        }

        if (AnimationsEnabled)
        {
            _spring.Target = 1;
            StartRendering();
        }
        else
        {
            _spring.SnapTo(1);
            ApplyVisual(1);
        }

        if (ViewModel?.IsEditingTitle == true)
        {
            StartEdit();
        }
    }

    private void Close()
    {
        if (!FolderPopup.IsOpen || _closing)
            return;

        StopInput();
        FinishEdit(save: true);

        if (!AnimationsEnabled || !IsVisible)
        {
            FinishClose();
            return;
        }

        PopupBody.IsHitTestVisible = false;
        _closing = true;
        _spring.Target = 0;
        StartRendering();
    }

    private void FinishClose()
    {
        _closing = false;
        StopRendering();
        FolderPopup.IsOpen = false;
    }

    private void StopAll()
    {
        StopInput();
        FinishEdit(save: false);
        FinishClose();
    }

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        if (FolderPopup.IsOpen)
            return;

        StopRendering();
        StopInput();
        FinishEdit(save: true);
        _subscribed?.CloseFolderPanel();
    }

    private void StartRendering()
    {
        if (_renderHooked) return;
        _renderHooked = true;
        _lastRender = TimeSpan.MinValue;
        CompositionTarget.Rendering += OnRendering;
    }

    private void StopRendering()
    {
        if (!_renderHooked) return;
        _renderHooked = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = (e as RenderingEventArgs)?.RenderingTime ?? TimeSpan.Zero;
        var dt = _lastRender == TimeSpan.MinValue ? 1.0 / 60.0 : Math.Clamp((now - _lastRender).TotalSeconds, 0.001, 0.05);
        _lastRender = now;

        _spring.Step(dt);
        ApplyVisual(_spring.Value);

        if (_spring.IsAtRest)
        {
            StopRendering();
            if (_closing)
                FinishClose();
        }
    }

    private void ApplyVisual(double progress)
    {
        var clamped = Math.Clamp(progress, 0.0, 1.0);
        PopupBody.Opacity = clamped;

        var scale = ScaleFrom + (1.0 - ScaleFrom) * clamped;
        PopupScale.ScaleX = scale;
        PopupScale.ScaleY = scale;

        var delta = ShiftDip * (1.0 - clamped);
        var edge = ViewModel?.OwnerViewModel?.Edge ?? DockEdge.Bottom;
        switch (edge)
        {
            case DockEdge.Top:
                PopupShift.X = 0;
                PopupShift.Y = -delta;
                break;
            case DockEdge.Left:
                PopupShift.X = -delta;
                PopupShift.Y = 0;
                break;
            case DockEdge.Right:
                PopupShift.X = delta;
                PopupShift.Y = 0;
                break;
            case DockEdge.Bottom:
            default:
                PopupShift.X = 0;
                PopupShift.Y = delta;
                break;
        }
    }

    #region Uygulama Tıklama ve Dışarı Sürükleme

    private void OnAppItemLeftDown(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        while (source is not null && source is not Border { DataContext: DockItemViewModel })
        {
            if (source == PopupBody) break;
            source = VisualTreeHelper.GetParent(source);
        }

        if (source is FrameworkElement { DataContext: DockItemViewModel item })
        {
            AppsItemsControl.CaptureMouse();
            _draggedItem = item;
            _appDragStart = e.GetPosition(PopupBody);
        }
    }

    private void OnAppItemMouseMove(object sender, MouseEventArgs e)
    {
        if (_draggedItem is null || e.LeftButton != MouseButtonState.Pressed)
            return;

        var current = e.GetPosition(PopupBody);
        var diff = current - _appDragStart;

        // Panel dışına sürüklendi mi denetle
        if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
        {
            var isOutside = current.X < 0 || current.X > PopupBody.ActualWidth ||
                            current.Y < 0 || current.Y > PopupBody.ActualHeight;

            if (isOutside && ViewModel is not null)
            {
                var item = _draggedItem;
                EndDrag();

                // Klasörden çıkar ve dock'a yerleştir
                var vm = ViewModel;
                vm.CloseFolderPanel();
                vm.OwnerViewModel?.RemoveAppFromFolder(vm.Folder.Id, item.Id, -1);
            }
        }
    }

    private void OnAppItemLeftUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggedItem is not null)
        {
            var item = _draggedItem;
            EndDrag();
            item.ClickCommand.Execute(null);
            ViewModel?.CloseFolderPanel();
            e.Handled = true;
        }
    }

    #endregion
}
