using Avalonia;
using Avalonia.Data.Converters;
using System.Globalization;

namespace Spondere.Client.UI.Views;

// Converts IsExpanded bool to caret character
public class ExpandCollapseConverter : IValueConverter
{
    public static readonly ExpandCollapseConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is true ? "\u25BE" : "\u25B8";
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}