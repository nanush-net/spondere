using CommunityToolkit.Mvvm.ComponentModel;
using Spondere.Client.UI.Layout;

namespace Spondere.Client.UI.ViewModels;

// A viewport groups all panes for one context (D-UI-002).
// Owns its layout tree root. The viewport is a tab in the center area.
public partial class ViewportViewModel : ObservableObject
{
    [ObservableProperty]
    private string _id = "";

    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private string _instanceName = "";

    [ObservableProperty]
    private ViewportContext _context;

    [ObservableProperty]
    private LayoutNode _layout = null!;

    // Replaces the layout root. Called by LayoutCommands when a split
    // or collapse operation affects the root node.
    public void ReplaceRoot(LayoutNode newRoot)
    {
        newRoot.Parent = null;
        Layout = newRoot;
    }
}
