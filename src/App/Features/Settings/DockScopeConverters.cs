using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Koy.Core.Dock;
using Koy.Core.Settings;

namespace Koy.App.Features.Settings;

/// <summary>
/// Dock ayar satırının seçili dock'ta görünmesi: bağlama <c>DockScope</c> (seçili stil, kenar ve 0.3 dock bayrağı) verilir,
/// parametre <see cref="DockSettings"/> özellik adıdır. Karar Core'daki <see cref="DockSettingsMatrix"/>'tedir; geçersiz satır
/// gizlenir (gri bırakılmaz).
/// </summary>
public sealed class DockScopeVisibilityConverter : IValueConverter
{
    public static readonly DockScopeVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not DockSettings dock || parameter is not string setting)
            return Visibility.Collapsed;

        // "@FullWidth" / "@Capsule": ayar değil, doğrudan stil kapısı (Windows karşılığı olan türetilmiş anahtarlar, ör. otomatik gizle).
        if (setting.StartsWith('@'))
            return (setting == "@FullWidth") == (dock.Style == DockStyleMode.FullWidth) ? Visibility.Visible : Visibility.Collapsed;

        return DockSettingsMatrix.IsApplicable(setting, dock) ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
