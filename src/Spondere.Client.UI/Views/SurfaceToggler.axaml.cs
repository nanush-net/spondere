using Avalonia.Controls;
using Avalonia.Interactivity;
using Spondere.Client.UI.Controls;
using Spondere.Client.UI.ViewModels;

namespace Spondere.Client.UI.Views;

public partial class SurfaceToggler : UserControl
{
    public SurfaceToggler()
    {
        InitializeComponent();
    }

    private void OnSurfaceClick(object sender, RoutedEventArgs e)
    {
        if (sender is not IconButton { Tag: PaneViewModel pane })
            return;

        // Guard: at least one pane must remain visible.
        if (pane.IsVisible)
        {
            // Count how many panes are currently visible.
            if (DataContext is ViewportViewModel vm)
            {
                int visibleCount = 0;
                foreach (PaneViewModel p in vm.AllPanes)
                    if (p.IsVisible) visibleCount++;

                if (visibleCount <= 1)
                    return; // last visible pane - ignore
            }
        }

        pane.IsVisible = !pane.IsVisible;
    }
}