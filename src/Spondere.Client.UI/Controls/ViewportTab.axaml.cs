using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace Spondere.Client.UI.Controls;

public partial class ViewportTab : UserControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<ViewportTab, string?>(nameof(Title));

    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<ViewportTab, bool>(nameof(IsActive));

    public static readonly StyledProperty<ICommand?> CloseCommandProperty =
        AvaloniaProperty.Register<ViewportTab, ICommand?>(nameof(CloseCommand));

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public ICommand? CloseCommand
    {
        get => GetValue(CloseCommandProperty);
        set => SetValue(CloseCommandProperty, value);
    }

    public ViewportTab()
    {
        InitializeComponent();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsActiveProperty)
        {
            PseudoClasses.Set(":active", change.NewValue is true);
        }
    }
}