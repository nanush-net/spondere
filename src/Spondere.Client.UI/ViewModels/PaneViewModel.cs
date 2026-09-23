using CommunityToolkit.Mvvm.ComponentModel;
using Spondere.Client.UI.Layout;

namespace Spondere.Client.UI.ViewModels;

// A single pane in a viewport: Projection, Config, Graph.
public partial class PaneViewModel : ObservableObject
{
    [ObservableProperty]
    private string _id = "";

    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private SurfaceType _surface;
}
