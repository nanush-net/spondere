using Avalonia;
using Avalonia.Controls.Primitives;

namespace Spondere.Client.UI.Controls;

public class StatusPill : TemplatedControl
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<StatusPill, string?>(nameof(Text));

    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<StatusPill, bool>(nameof(IsActive));

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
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