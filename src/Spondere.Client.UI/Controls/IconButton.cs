using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Lucide.Avalonia;

namespace Spondere.Client.UI.Controls;

public class IconButton : TemplatedControl
{
    public static readonly StyledProperty<LucideIconKind?> KindProperty =
        AvaloniaProperty.Register<IconButton, LucideIconKind?>(nameof(Kind));

    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<IconButton, bool>(nameof(IsActive));

    public static readonly StyledProperty<AccentDirection> AccentDirectionProperty =
        AvaloniaProperty.Register<IconButton, AccentDirection>(nameof(AccentDirection));

    public static readonly StyledProperty<double> IconSizeProperty =
        AvaloniaProperty.Register<IconButton, double>(nameof(IconSize), 16);

    public static readonly StyledProperty<string?> TooltipTextProperty =
        AvaloniaProperty.Register<IconButton, string?>(nameof(TooltipText));

    public LucideIconKind? Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public AccentDirection AccentDirection
    {
        get => GetValue(AccentDirectionProperty);
        set => SetValue(AccentDirectionProperty, value);
    }

    public double IconSize
    {
        get => GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public string? TooltipText
    {
        get => GetValue(TooltipTextProperty);
        set => SetValue(TooltipTextProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsActiveProperty)
        {
                    if (change.NewValue is true)
            PseudoClasses.Add(":active");
        else
            PseudoClasses.Remove(":active");
        }
    }
}