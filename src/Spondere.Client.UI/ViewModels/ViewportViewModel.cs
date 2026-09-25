using System.Collections.ObjectModel;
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
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string _title = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string _instanceName = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string _streamName = "";

    [ObservableProperty]
    private string _streamId = "";

    [ObservableProperty]
    private StreamStatus _streamStatus = StreamStatus.Idle;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private ViewportContext _context;

    [ObservableProperty]
    private LayoutNode _layout = null!;

    // Display name for the viewport tab, depends on context:
    // Stream -> StreamName, InstanceSettings -> InstanceName, Standalone -> Title
    public string DisplayName => Context switch
    {
        ViewportContext.Stream => StreamName,
        ViewportContext.InstanceSettings => InstanceName,
        ViewportContext.Standalone => Title,
        _ => Title
    };

    // Flattened collection of all panes across the layout tree.
    // The surface toggler binds to this - it does not walk the tree.
    public ObservableCollection<PaneViewModel> AllPanes { get; } = [];

    // Replaces the layout root. Called by LayoutCommands when a split
    // or collapse operation affects the root node.
    public void ReplaceRoot(LayoutNode newRoot)
    {
        newRoot.Parent = null;
        Layout = newRoot;
    }
}