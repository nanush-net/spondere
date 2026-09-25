using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Spondere.Client.UI.Views;

public partial class MainWindow : Window
{
    private const int ResizeEdge = 8;

    public MainWindow()
    {
        InitializeComponent();
        PropertyChanged += OnWindowPropertyChanged;
    }

    // Add the "viewport-tab" style class to each generated TabItem container.
    // Classes is not an AvaloniaProperty, so it can't be set via a Style setter.
    private void OnViewportTabContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container is TabItem tabItem)
        {
            tabItem.Classes.Add("viewport-tab");
        }
    }

    // Toggle corner radius: rounded when normal, square when maximized/fullscreen.
    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == WindowStateProperty)
        {
            var state = (WindowState)e.NewValue!;
            var radius = state is WindowState.Maximized or WindowState.FullScreen
                ? new CornerRadius(0)
                : new CornerRadius(8);
            ContentBorder.CornerRadius = radius;
        }
    }

    // Set resize cursor based on pointer position relative to window edges.
    private void OnWindowPointerMoved(object? sender, PointerEventArgs e)
    {
        if (WindowState is WindowState.Maximized or WindowState.FullScreen)
        {
            Cursor = Cursor.Default;
            return;
        }

        var pos = e.GetPosition(this);
        Cursor = ComputeResizeCursor(pos, Bounds.Width, Bounds.Height);
    }

    private static Cursor ComputeResizeCursor(Point pos, double w, double h)
    {
        var nearLeft = pos.X < ResizeEdge;
        var nearRight = pos.X > w - ResizeEdge;
        var nearTop = pos.Y < ResizeEdge;
        var nearBottom = pos.Y > h - ResizeEdge;

        // Corners take priority
        if ((nearLeft && nearTop) || (nearRight && nearBottom))
            return new Cursor(StandardCursorType.SizeAll);
        if ((nearRight && nearTop) || (nearLeft && nearBottom))
            return new Cursor(StandardCursorType.SizeAll);
        if (nearLeft || nearRight)
            return new Cursor(StandardCursorType.SizeWestEast);
        if (nearTop || nearBottom)
            return new Cursor(StandardCursorType.SizeNorthSouth);
        return Cursor.Default;
    }
}