using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Lucide.Avalonia;
using System.Windows.Input;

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

    public static readonly StyledProperty<ICommand?> CommandProperty =
        AvaloniaProperty.Register<IconButton, ICommand?>(nameof(Command));

    public static readonly StyledProperty<object?> CommandParameterProperty =
        AvaloniaProperty.Register<IconButton, object?>(nameof(CommandParameter));

    // Routed click event - fires on pointer release within the control.
    public static readonly RoutedEvent<RoutedEventArgs> ClickEvent =
        RoutedEvent.Register<IconButton, RoutedEventArgs>(nameof(Click), RoutingStrategies.Bubble);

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

    public ICommand? Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public object? CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    public event EventHandler<RoutedEventArgs>? Click
    {
        add => AddHandler(ClickEvent, value);
        remove => RemoveHandler(ClickEvent, value);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        RaiseEvent(new RoutedEventArgs(ClickEvent));

        if (Command?.CanExecute(CommandParameter) == true)
            Command.Execute(CommandParameter);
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