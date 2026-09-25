using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Lucide.Avalonia;
using System;

namespace Spondere.Client.UI.Views;

public partial class TopBar : UserControl
{
    private Window? _window;
    private DateTime _lastCatcherRelease;
    private static readonly TimeSpan DoubleClickThreshold = TimeSpan.FromMilliseconds(500);

    public TopBar()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        _window = VisualRoot as Window ?? this.FindAncestorOfType<Window>();

        if (_window != null)
        {
            _window.PropertyChanged += OnWindowPropertyChanged;
            _window.Opened += OnWindowOpened;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        if (_window != null)
        {
            _window.PropertyChanged -= OnWindowPropertyChanged;
            _window.Opened -= OnWindowOpened;
            _window = null;
        }
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        UpdateMaximizeIcon(_window?.WindowState ?? WindowState.Normal);
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty)
            UpdateMaximizeIcon((WindowState)e.NewValue!);
    }

    private void UpdateMaximizeIcon(WindowState state)
    {
        if (MaximizeIcon != null)
            MaximizeIcon.Kind = state == WindowState.Maximized
                ? LucideIconKind.Copy
                : LucideIconKind.Square;
    }

    // Double-click detection on the catcher button.
    // ElementRole="TitleBar" consumes PointerPressed, but PointerReleased fires.
    // Two releases within 500ms = double-click = toggle maximize/restore.
    private void OnCatcherPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var now = DateTime.UtcNow;
        if (now - _lastCatcherRelease < DoubleClickThreshold)
        {
            _lastCatcherRelease = DateTime.MinValue;
            if (_window != null)
            {
                _window.WindowState = _window.WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;
            }
        }
        else
        {
            _lastCatcherRelease = now;
        }
    }

    private void OnMinimize(object? sender, RoutedEventArgs e)
    {
        if (_window != null)
            _window.WindowState = WindowState.Minimized;
    }

    private void OnMaximize(object? sender, RoutedEventArgs e)
    {
        if (_window != null)
        {
            _window.WindowState = _window.WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e)
    {
        _window?.Close();
    }
}