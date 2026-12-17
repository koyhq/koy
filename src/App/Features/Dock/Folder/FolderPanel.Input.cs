using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Koy.Core.Dock;
using Koy.Platform.Shell;

namespace Koy.App.Features.Dock.Folder;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "WPF denetimi yeniden yüklenebilir. Her kapanışta ve Unloaded olayında StopInput kancayı bırakır.")]
public partial class FolderPanel
{
    private OutsideClickHook? _outside;

    private void OnPopupOpened(object? sender, EventArgs e)
    {
        if (FolderPopup.IsOpen && !_closing)
            StartInput();
    }

    private void StartInput()
    {
        // Dock etkinleşmez. Menüyle aynı kısa ömürlü kanca, diğer uygulamalara tıklamayı engellemez.
        if (_outside is not null)
            return;

        var vm = ViewModel;
        _outside = new OutsideClickHook((x, y) => Dispatcher.BeginInvoke(() =>
        {
            if (vm != ViewModel || !FolderPopup.IsOpen || _closing)
                return;

            var insidePanel = DockContextMenuManager.IsPointInsideVisual(PopupBody, x, y);
            var onFolder = PlacementTarget is FrameworkElement target &&
                DockContextMenuManager.IsPointInsideVisual(target, x, y);
            if (DockFolders.ShouldDismissPanel(insidePanel, onFolder))
                vm?.CloseFolderPanel();
        }));
        _outside.Start();
        FocusPanel();
    }

    private void StopInput()
    {
        _outside?.Dispose();
        _outside = null;
        EndDrag();
    }

    private void EndDrag()
    {
        _draggedItem = null;
        if (AppsItemsControl.IsMouseCaptured)
            AppsItemsControl.ReleaseMouseCapture();
    }

    private void FocusPanel()
    {
        // Sağ tık menüsü kapanırken WPF eski odağı geri yükler. Panelin kendi HWND'sini bundan sonra etkinleştir.
        Dispatcher.InvokeAsync(() =>
        {
            if (_closing || !FolderPopup.IsOpen || PresentationSource.FromVisual(PopupBody) is not HwndSource source)
                return;

            WindowStyles.SetNoActivate(source.Handle, false);
            WindowStyles.SetForeground(source.Handle);
            if (_isEditing)
            {
                TitleTextBox.Focus();
                TitleTextBox.SelectAll();
            }
            else
            {
                PopupBody.Focus();
            }
        }, DispatcherPriority.Input);
    }

    private void OnPanelKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_isEditing)
                FinishEdit(save: false);
            else
                ViewModel?.CloseFolderPanel();
            e.Handled = true;
        }
        else if (_isEditing && e.Key == Key.Enter && TitleTextBox.IsKeyboardFocusWithin)
        {
            FinishEdit(save: true);
            e.Handled = true;
        }
    }

    private void OnPanelMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_isEditing && !TitleTextBox.IsMouseOver && !EditActions.IsMouseOver)
            FinishEdit(save: true);
    }

    private void OnTitleClick(object sender, MouseButtonEventArgs e)
    {
        StartEdit();
        e.Handled = true;
    }

    private void OnRenameButtonClick(object sender, RoutedEventArgs e) => StartEdit();
    private void OnSaveClick(object sender, RoutedEventArgs e) => FinishEdit(save: true);
    private void OnCancelClick(object sender, RoutedEventArgs e) => FinishEdit(save: false);

    private void StartEdit()
    {
        if (_isEditing || ViewModel is not { } vm)
            return;

        _isEditing = true;
        vm.IsEditingTitle = true;
        TitleTextBlock.Visibility = TitleActions.Visibility = Visibility.Collapsed;
        TitleTextBox.Visibility = EditActions.Visibility = Visibility.Visible;
        // Taslak ayrı kalır. Uygulama listesi yenilenirken başlık tekrar bağlanabilir.
        TitleTextBox.Text = vm.Title;
        FocusPanel();
    }

    private void FinishEdit(bool save)
    {
        if (!_isEditing)
            return;

        _isEditing = false;
        if (_subscribed is { } vm)
        {
            vm.IsEditingTitle = false;
            if (save)
                vm.CommitName(TitleTextBox.Text);
        }

        if (PopupBody.IsKeyboardFocusWithin)
            PopupBody.Focus();
        TitleTextBox.Visibility = EditActions.Visibility = Visibility.Collapsed;
        TitleTextBlock.Visibility = TitleActions.Visibility = Visibility.Visible;
    }
}
