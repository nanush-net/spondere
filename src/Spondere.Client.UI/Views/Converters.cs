using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;
using Spondere.Client.UI.Layout;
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

// Maps StreamStatus to the functional color brush.
// idle = InfoWashBrush, running = InfoBrush, Hitl = WarningBrush,
// Error = DangerBrush, Done = SuccessBrush.
public class StreamStatusToBrushConverter : IValueConverter
{
    public static readonly StreamStatusToBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not StreamStatus status)
            return null;

        string key = status switch
        {
            StreamStatus.Idle => "NeutralBrush",
            StreamStatus.Running => "InfoBrush",
            StreamStatus.Hitl => "WarningBrush",
            StreamStatus.Error => "DangerBrush",
            StreamStatus.Done => "SuccessBrush",
            _ => ""
        };

        if (string.IsNullOrEmpty(key))
            return null;

        if (Application.Current?.TryFindResource(key, out var resource) == true)
            return resource as IBrush;

        return null;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

// Returns true when the viewport context is Stream (shows stream blocks in header).
public class ViewportContextToBoolConverter : IValueConverter
{
    public static readonly ViewportContextToBoolConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is ViewportContext ctx && ctx == ViewportContext.Stream;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

// Maps StreamStatus to display string.
public class StreamStatusToStringConverter : IValueConverter
{
    public static readonly StreamStatusToStringConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not StreamStatus status)
            return null;

        return status switch
        {
            StreamStatus.Idle => "Idle",
            StreamStatus.Running => "Running",
            StreamStatus.Hitl => "HITL",
            StreamStatus.Error => "Error",
            StreamStatus.Done => "Done",
            _ => null
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

// Aligns a chat message bubble: user messages to the right, everything else
// to the left.
public class MessageRoleToAlignmentConverter : IValueConverter
{
    public static readonly MessageRoleToAlignmentConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is string role && role == "user"
            ? HorizontalAlignment.Right
            : HorizontalAlignment.Left;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

// Bubble background by role: user messages carry the primary accent wash,
// everything else sits on Bg1.
public class MessageRoleToBrushConverter : IValueConverter
{
    public static readonly MessageRoleToBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string key = value is string role && role == "user" ? "PrimaryWashBrush" : "Bg1Brush";

        if (Application.Current?.TryFindResource(key, out var resource) == true)
            return resource as IBrush;

        return null;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

// Uppercases a string for eyebrow labels.
public class StringToUpperConverter : IValueConverter
{
    public static readonly StringToUpperConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is string s ? s.ToUpperInvariant() : value;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
