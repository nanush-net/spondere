using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Spondere.Client.UI.ViewModels;

namespace Spondere.Client.UI.Layout;

// Tab group: panes as tabs. The simplest layout node.
// Commands here are the input seam - the pane menu calls them now,
// drag-drop will call them later. They delegate to LayoutCommands.
//
// Each command carries a CanExecute that delegates to the LayoutCommands
// predicate, so the pane menu greys out actions that are not possible.
public partial class TabNode : LayoutNode
{
    [ObservableProperty]
    private ObservableCollection<PaneViewModel> _panes = [];

    [ObservableProperty]
    private PaneViewModel? _activePane;

    // Remove a pane and keep ActivePane pointing at a member of Panes.
    // If the removed pane was the active tab, the first remaining pane
    // takes over - otherwise ActivePane would dangle at a pane that left,
    // and a later tab switch would wrongly deactivate it.
    public void RemovePane(PaneViewModel pane)
    {
        Panes.Remove(pane);
        if (ReferenceEquals(ActivePane, pane))
            ActivePane = Panes.Count > 0 ? Panes[0] : null;
    }

    // Set by ViewportViewModel when this node is the layout root.
    // Allows commands to replace the root when a split creates a new root.
    internal ViewportViewModel? OwnerViewport { get; set; }

    // True when this node is the layout root (no parent).
    public bool IsRoot => Parent is null;

    // --- CanExecute delegates (shared predicates live in LayoutCommands) ---

    private bool CanSplitAny(PaneViewModel? pane) => pane is not null && LayoutCommands.CanSplit(this);
    private bool CanSwapUpCmd(PaneViewModel? pane) => pane is not null && LayoutCommands.CanSwap(this, LayoutDirection.Up);
    private bool CanSwapDownCmd(PaneViewModel? pane) => pane is not null && LayoutCommands.CanSwap(this, LayoutDirection.Down);
    private bool CanSwapLeftCmd(PaneViewModel? pane) => pane is not null && LayoutCommands.CanSwap(this, LayoutDirection.Left);
    private bool CanSwapRightCmd(PaneViewModel? pane) => pane is not null && LayoutCommands.CanSwap(this, LayoutDirection.Right);
    private bool CanMoveIntoUpCmd(PaneViewModel? pane) => pane is not null && LayoutCommands.CanMoveInto(this, LayoutDirection.Up);
    private bool CanMoveIntoDownCmd(PaneViewModel? pane) => pane is not null && LayoutCommands.CanMoveInto(this, LayoutDirection.Down);
    private bool CanMoveIntoLeftCmd(PaneViewModel? pane) => pane is not null && LayoutCommands.CanMoveInto(this, LayoutDirection.Left);
    private bool CanMoveIntoRightCmd(PaneViewModel? pane) => pane is not null && LayoutCommands.CanMoveInto(this, LayoutDirection.Right);
    private bool CanTabModeCmd(PaneViewModel? pane) => pane is not null && LayoutCommands.CanCollapse(this);

    [RelayCommand(CanExecute = nameof(CanSplitAny))]
    public void SplitRight(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Split(this, pane, SplitOrientation.Horizontal, paneGoesFirst: false, OwnerViewport);
    }

    [RelayCommand(CanExecute = nameof(CanSplitAny))]
    public void SplitLeft(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Split(this, pane, SplitOrientation.Horizontal, paneGoesFirst: true, OwnerViewport);
    }

    [RelayCommand(CanExecute = nameof(CanSplitAny))]
    public void SplitDown(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Split(this, pane, SplitOrientation.Vertical, paneGoesFirst: false, OwnerViewport);
    }

    [RelayCommand(CanExecute = nameof(CanSplitAny))]
    public void SplitUp(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Split(this, pane, SplitOrientation.Vertical, paneGoesFirst: true, OwnerViewport);
    }

    [RelayCommand(CanExecute = nameof(CanSwapUpCmd))]
    public void SwapUp(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Swap(this, pane, LayoutDirection.Up);
    }

    [RelayCommand(CanExecute = nameof(CanSwapDownCmd))]
    public void SwapDown(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Swap(this, pane, LayoutDirection.Down);
    }

    [RelayCommand(CanExecute = nameof(CanSwapLeftCmd))]
    public void SwapLeft(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Swap(this, pane, LayoutDirection.Left);
    }

    [RelayCommand(CanExecute = nameof(CanSwapRightCmd))]
    public void SwapRight(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.Swap(this, pane, LayoutDirection.Right);
    }

    // Move the pane into the existing adjacent cell's tab group
    // (unlike Split, which creates a new cell).
    [RelayCommand(CanExecute = nameof(CanMoveIntoLeftCmd))]
    public void MoveIntoLeft(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.MoveInto(this, pane, LayoutDirection.Left, OwnerViewport);
    }

    [RelayCommand(CanExecute = nameof(CanMoveIntoRightCmd))]
    public void MoveIntoRight(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.MoveInto(this, pane, LayoutDirection.Right, OwnerViewport);
    }

    [RelayCommand(CanExecute = nameof(CanMoveIntoUpCmd))]
    public void MoveIntoUp(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.MoveInto(this, pane, LayoutDirection.Up, OwnerViewport);
    }

    [RelayCommand(CanExecute = nameof(CanMoveIntoDownCmd))]
    public void MoveIntoDown(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.MoveInto(this, pane, LayoutDirection.Down, OwnerViewport);
    }

    [RelayCommand(CanExecute = nameof(CanTabModeCmd))]
    public void TabMode(PaneViewModel? pane)
    {
        if (pane is null) return;
        LayoutCommands.CollapseSplit(this, pane, OwnerViewport);
    }
}
