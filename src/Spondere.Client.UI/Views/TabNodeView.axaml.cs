using Avalonia.Controls;
using Avalonia.Interactivity;
using Spondere.Client.UI.Controls;
using Spondere.Client.UI.Layout;
using Spondere.Client.UI.ViewModels;

namespace Spondere.Client.UI.Views;

public partial class TabNodeView : UserControl
{
    public TabNodeView()
    {
        InitializeComponent();
    }

    // Typed reorder delegate for the TabStrip (avoids reflection; keeps the
    // ObservableCollection.Move single-notify semantics).
    public System.Action<int, int> ReorderPanes =>
        (from, to) => (DataContext as TabNode)?.Panes.Move(from, to);

    // Left-click on the ellipsis opens the pane menu. (Right-click also opens
    // it via the default ContextMenu behavior.)
    private void OnPaneMenuClick(object? sender, RoutedEventArgs e)
    {
        if (sender is IconButton { ContextMenu: { } menu } button)
            menu.Open(button);
    }
}
