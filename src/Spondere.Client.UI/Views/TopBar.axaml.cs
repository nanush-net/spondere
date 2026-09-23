using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Spondere.Client.UI.Views;

public partial class TopBar : UserControl
{
    public TopBar()
    {
        InitializeComponent();
    }

    private void OnMinimize(object? sender, RoutedEventArgs e)
    {
        if (VisualRoot is Window window)
            window.WindowState = WindowState.Minimized;
    }

    private void OnMaximize(object? sender, RoutedEventArgs e)
    {
        if (VisualRoot is Window window)
        {
            window.WindowState = window.WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e)
    {
        if (VisualRoot is Window window)
            window.Close();
    }
}