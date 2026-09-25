using CommunityToolkit.Mvvm.ComponentModel;
using Spondere.Client.UI.Layout;

namespace Spondere.Client.UI.ViewModels;

// A single pane in a viewport: Projection, Config, Graph.
// IconName is set at creation by whoever knows what the pane represents.
// The view layer maps IconName to a Lucide icon kind.
public partial class PaneViewModel : ObservableObject
{
    [ObservableProperty]
    private string _id = "";

    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private SurfaceType _surface;

    [ObservableProperty]
    private bool _isVisible = true;

    // Icon identity (e.g. "MessageSquare", "Settings", "Share2").
    // Set once at creation - does not change.
    public string IconName { get; set; } = "";
}