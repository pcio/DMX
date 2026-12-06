using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace Pcio.Lighting.App.Converters;

public sealed class HexColorToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string color && ColorConverter.ConvertFromString(color) is Color parsedColor)
        {
            return new SolidColorBrush(parsedColor);
        }

        return Brushes.Transparent;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
