using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Spondere.Client.UI.ViewModels;

namespace Spondere.Client.UI.Layout;

// Tab group: panes as tabs in a TabControl. The simplest layout node.
// Commands here are the input seam - right-click menu calls them now,
// drag-drop will call them later. They delegate to LayoutCommands.
public partial class TabNode : LayoutNode
{
    [ObservableProperty]
    private ObservableCollection<PaneViewModel> _panes = [];

    [ObservableProperty]
    private PaneViewModel? _activePane;

    // Set by ViewportViewModel when this node is the layout root.
    // Allows commands to replace the root when a split creates a new root.
    internal ViewportViewModel? OwnerViewport { get; set; }

    // True when this node is the layout root (no parent).
    // Root TabNodes hide the tab strip; non-root show capsule tabs.
    public bool IsRoot => Parent is null;

    [RelayCommand]
    public void SplitRight(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Split(this, pane, SplitOrientation.Horizontal, paneGoesFirst: false, OwnerViewport);
    }

    [RelayCommand]
    public void SplitLeft(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Split(this, pane, SplitOrientation.Horizontal, paneGoesFirst: true, OwnerViewport);
    }

    [RelayCommand]
    public void SplitDown(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Split(this, pane, SplitOrientation.Vertical, paneGoesFirst: false, OwnerViewport);
    }

    [RelayCommand]
    public void SplitUp(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Split(this, pane, SplitOrientation.Vertical, paneGoesFirst: true, OwnerViewport);
    }

    [RelayCommand]
    public void SwapUp(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Swap(this, pane, SwapDirection.Up);
    }

    [RelayCommand]
    public void SwapDown(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Swap(this, pane, SwapDirection.Down);
    }

    [RelayCommand]
    public void SwapLeft(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Swap(this, pane, SwapDirection.Left);
    }

    [RelayCommand]
    public void SwapRight(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Swap(this, pane, SwapDirection.Right);
    }

    [RelayCommand]
    public void TabMode(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.CollapseSplit(this, pane, OwnerViewport);
    }
}
