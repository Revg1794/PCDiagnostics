using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.App;

public sealed class SeverityToBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture)
    {
        return value switch
        {
            Severity.Critical => new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28)),
            Severity.Warning => new SolidColorBrush(Color.FromRgb(0xE6, 0xA7, 0x00)),
            Severity.Ok => new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32)),
            _ => new SolidColorBrush(Color.FromRgb(0x9A, 0xA0, 0xA6)),
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public static readonly BoolToVisibilityConverter Instance = new();

    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
