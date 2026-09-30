using CommunityToolkit.Mvvm.ComponentModel;
using Lucide.Avalonia;
using Spondere.Client.UI.Layout;

namespace Spondere.Client.UI.ViewModels;

// A single pane in a viewport. Surface is the semantic kind (Projection, Config,
// Graph); Icon is the pane's identity, set at creation by whoever knows what the
// pane represents. The pane owns its icon - the view renders it directly.
public partial class PaneViewModel : ObservableObject
{
    [ObservableProperty]
    private string _id = "";

    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private SurfaceType _surface;

    [ObservableProperty]
    private LucideIconKind _icon;

    // The content view model assigned by the shell. object? so the pane has no
    // type dependency on projection (or any other content) VMs. Shell/content
    // separation (D-UI-041): the pane is a shell vehicle; the content VM is
    // platform-agnostic.
    [ObservableProperty]
    private object? _content;
}
