using CommunityToolkit.Mvvm.ComponentModel;

namespace Spondere.Client.UI.Layout;

// Split container: two child LayoutNodes separated by a GridSplitter.
// Children can be TabNodes or further SplitNodes (recursive).
public partial class SplitNode : LayoutNode
{
    [ObservableProperty]
    private LayoutNode _first = null!;

    [ObservableProperty]
    private LayoutNode _second = null!;

    [ObservableProperty]
    private SplitOrientation _orientation;

    [ObservableProperty]
    private float _proportion = 0.5f;
}
