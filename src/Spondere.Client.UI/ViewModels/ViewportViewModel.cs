using CommunityToolkit.Mvvm.ComponentModel;
using Lucide.Avalonia;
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
    private string _eventStreamId = "";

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
        ViewportContext.Instance => InstanceName,
        ViewportContext.Archetype => Title,
        _ => Title
    };

    public LucideIconKind Icon => Context switch
    {
        ViewportContext.Stream          => LucideIconKind.EthernetPort,
        ViewportContext.Instance        => LucideIconKind.FileBox,
        ViewportContext.Archetype       => LucideIconKind.Box,
        ViewportContext.Catalog         => LucideIconKind.LayoutGrid,
        ViewportContext.Admin           => LucideIconKind.Settings,
        _                               => LucideIconKind.Dot
    };

    // Replaces the layout root. Called by LayoutCommands when a split
    // or collapse operation affects the root node.
    public void ReplaceRoot(LayoutNode newRoot)
    {
        newRoot.Parent = null;
        Layout = newRoot;
    }
}
