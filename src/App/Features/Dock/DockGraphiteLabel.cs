using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Koy.App.Features.Notch;
using Koy.Core.Dock;

namespace Koy.App.Features.Dock;

/// <summary>
/// Grafit dock'un hover etiketi: simgenin üstünde kabarık #1C1B1E hap (12 DIP yarı kalın metin, 1 px ışık, 2 px gölge
/// çizgisi). Dock penceresi içeriği kadar küçük olduğundan etiket ayrı bir açılır pencerede (Popup) durur; pencere başına
/// tek örnek; pencerenin ağacına eklenir (DataContext ve pencerenin Grafit renkleri ondan gelir). Saydamlık ve aşağıdan kayma <see cref="DockGraphiteViewModel"/>'in kare adımından gelir.
/// Tıklamayı yakalamaz.
/// </summary>
public static class DockGraphiteLabel
{
    public static Popup Create(FrameworkElement owner)
    {
        var popup = new LabelPopup
        {
            AllowsTransparency = true,
            StaysOpen = true,
            Focusable = false,
            IsHitTestVisible = false,
            Placement = PlacementMode.Custom,
            Child = CreateTile(owner),
        };
        popup.CustomPopupPlacementCallback = (popupSize, targetSize, _) => Place(owner, popupSize, targetSize);
        popup.SetBinding(Popup.PlacementTargetProperty, new Binding("Graphite.LabelTarget"));
        popup.SetBinding(Popup.IsOpenProperty, new Binding("Graphite.IsLabelOpen"));
        return popup;
    }

    /// <summary>Etiketin kendisi (açılır pencere içeriği). UiSnapshots aynı parçayı ekrana çıkarmadan çizer.</summary>
    public static FrameworkElement CreateTile(FrameworkElement owner)
    {
        var text = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "KoyDockGraphiteText");
        text.SetBinding(TextBlock.TextProperty, new Binding("Graphite.LabelText"));

        var tile = new NotchTile
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 5, 12, 5),
            BorderThickness = new Thickness(1),
            BorderBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x8C, 0, 0, 0))),
            Child = text,
            // Gölge çizgisi 2 DIP aşağı taşar: açılır pencere onu da kapsasın.
            Margin = new Thickness(0, 0, 0, NotchLook.ShadowOffset),
            RenderTransform = new TranslateTransform(),
        };
        tile.SetResourceReference(Border.BackgroundProperty, "KoyDockGraphiteTile");
        tile.SetBinding(NotchLook.DepthProperty, new Binding("Graphite.UsesDepth"));
        tile.SetBinding(UIElement.OpacityProperty, new Binding("Graphite.LabelOpacity"));
        BindingOperations.SetBinding(tile.RenderTransform, TranslateTransform.YProperty,
            new Binding("Graphite.LabelRise") { Converter = RiseConverter.Instance, ConverterParameter = owner });

        return tile;
    }

    /// <summary>
    /// Etiketin yeri: simgenin ortasında, ekranın ortasına doğru (alt kenarda üstte) <see cref="DockGraphiteViewModel.LabelGap"/>
    /// kadar uzakta. Boyutlar aygıt pikselinde gelir; aralık hedefin ölçeğiyle çevrilir.
    /// </summary>
    private static CustomPopupPlacement[] Place(FrameworkElement owner, Size popupSize, Size targetSize)
    {
        if (owner.DataContext is not DockViewModel { Graphite: { } g })
            return [];

        var scale = VisualTreeHelper.GetDpi(owner).DpiScaleY;
        var gap = g.LabelGap * scale;
        var point = g.Edge switch
        {
            DockEdge.Top => new Point((targetSize.Width - popupSize.Width) / 2, targetSize.Height + gap),
            DockEdge.Left => new Point(targetSize.Width + gap, (targetSize.Height - popupSize.Height) / 2),
            DockEdge.Right => new Point(-popupSize.Width - gap, (targetSize.Height - popupSize.Height) / 2),
            _ => new Point((targetSize.Width - popupSize.Width) / 2, -popupSize.Height - gap),
        };
        return [new CustomPopupPlacement(point, PopupPrimaryAxis.None)];
    }

    /// <summary>
    /// Açıkken hedefi değişen (komşu simgeye geçilen) etiket yeni simgenin üstüne taşınır. Popup hedef değişince kendini
    /// yeniden yerleştirmez; kayma değerinin değişmesi yerleşimi yeniler (pencere yıkılmadan).
    /// </summary>
    private sealed class LabelPopup : Popup
    {
        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == PlacementTargetProperty && IsOpen && e.NewValue is not null)
            {
                var offset = HorizontalOffset;
                HorizontalOffset = offset + 0.01;
                HorizontalOffset = offset;
            }
        }
    }

    // Etiket ekranın ortasından gelir: alt kenarda aşağıdan yukarı, üst kenarda yukarıdan aşağı kayar.
    private sealed class RiseConverter : IValueConverter
    {
        public static readonly RiseConverter Instance = new();

        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            value is double rise && parameter is FrameworkElement { DataContext: DockViewModel vm }
                ? (vm.Edge == DockEdge.Top ? -rise : vm.IsVertical ? 0.0 : rise)
                : 0.0;

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            Binding.DoNothing;
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
