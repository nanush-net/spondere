using Avalonia;
using Avalonia.Controls.Primitives;
using Lucide.Avalonia;

namespace Spondere.Client.UI.Controls;

// A single tab button: leading icon (optional) + title + a trailing Actions
// slot. Shared by pane tabs and viewport tabs, so the tab face is edited in one
// place. TabStrip owns selection/drag; it marks the item container with the
// active class, which this control's styles key off.
public class TabButton : TemplatedControl
{
    public static readonly StyledProperty<LucideIconKind?> IconProperty =
        AvaloniaProperty.Register<TabButton, LucideIconKind?>(nameof(Icon));

    public static readonly StyledProperty<double> IconSizeProperty =
        AvaloniaProperty.Register<TabButton, double>(nameof(IconSize), 12);

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<TabButton, string?>(nameof(Title));

    // Trailing content (a menu button or close button), supplied by the consumer.
    public static readonly StyledProperty<object?> ActionsProperty =
        AvaloniaProperty.Register<TabButton, object?>(nameof(Actions));

    public LucideIconKind? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public double IconSize
    {
        get => GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }
}
