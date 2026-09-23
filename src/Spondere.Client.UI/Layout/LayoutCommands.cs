using Spondere.Client.UI.ViewModels;

namespace Spondere.Client.UI.Layout;

// Static operations on the layout tree. Called by TabNode commands.
// The tree root is reached by walking up the Parent chain from the source TabNode.
// These operations mutate the tree in place - the view reacts via observable properties.
public static class LayoutCommands
{
    // Extract pane from sourceTab, wrap source and new tab in a SplitNode.
    // paneGoesFirst: if true, pane goes to First slot (left/top); else Second (right/bottom).
    // ownerViewport: needed to replace the root when sourceTab is the layout root.
    public static void Split(TabNode sourceTab, PaneViewModel pane, SplitOrientation orientation, bool paneGoesFirst, ViewportViewModel? ownerViewport)
    {
        SplitNode? originalParent = sourceTab.Parent;

        sourceTab.Panes.Remove(pane);

        TabNode newTab = new() { OwnerViewport = ownerViewport };
        newTab.Panes.Add(pane);
        newTab.ActivePane = pane;

        if (sourceTab.Panes.Count == 0)
        {
            sourceTab.Panes.Add(pane);
            sourceTab.ActivePane = pane;
            return;
        }

        SplitNode split = new()
        {
            Orientation = orientation,
            First = paneGoesFirst ? newTab : sourceTab,
            Second = paneGoesFirst ? sourceTab : newTab,
            Proportion = 0.5f
        };

        newTab.Parent = split;
        sourceTab.Parent = split;

        if (originalParent is not null)
        {
            if (ReferenceEquals(originalParent.First, sourceTab))
                originalParent.First = split;
            else
                originalParent.Second = split;
            split.Parent = originalParent;
        }
        else if (ownerViewport is not null)
        {
            ownerViewport.ReplaceRoot(split);
        }
    }

    // Swap the source tab's position with the adjacent cell in the given direction.
    public static void Swap(TabNode sourceTab, PaneViewModel pane, SwapDirection direction)
    {
        SplitNode? parent = sourceTab.Parent;
        if (parent is null)
            return;

        bool isHorizontal = direction is SwapDirection.Left or SwapDirection.Right;
        if (isHorizontal && parent.Orientation != SplitOrientation.Horizontal)
            return;
        if (!isHorizontal && parent.Orientation != SplitOrientation.Vertical)
            return;

        bool sourceIsFirst = ReferenceEquals(parent.First, sourceTab);
        bool wantSwap = direction switch
        {
            SwapDirection.Left or SwapDirection.Up => !sourceIsFirst,
            SwapDirection.Right or SwapDirection.Down => sourceIsFirst,
            _ => false
        };

        if (!wantSwap)
            return;

        (parent.First, parent.Second) = (parent.Second, parent.First);
        parent.First.Parent = parent;
        parent.Second.Parent = parent;
    }

    // Collapse the split containing sourceTab back to tab mode.
    // The pane joins the sibling TabNode. The sibling becomes the new root
    // (or replaces the split in the grandparent).
    public static void CollapseSplit(TabNode sourceTab, PaneViewModel pane, ViewportViewModel? ownerViewport)
    {
        SplitNode? parent = sourceTab.Parent;
        if (parent is null)
            return;

        LayoutNode sibling = ReferenceEquals(parent.First, sourceTab)
            ? parent.Second
            : parent.First;

        if (sibling is not TabNode targetTab)
            return;

        // Move the pane to the sibling.
        sourceTab.Panes.Remove(pane);
        targetTab.Panes.Add(pane);
        targetTab.ActivePane = pane;

        // The sibling replaces the split entirely - whether or not the source
        // tab has remaining panes, the split is gone. Remaining panes in the
        // source tab join the sibling too.
        foreach (PaneViewModel remaining in sourceTab.Panes.ToArray())
        {
            targetTab.Panes.Add(remaining);
        }
        sourceTab.Panes.Clear();

        // Ensure the surviving tab can become root if needed.
        targetTab.OwnerViewport = ownerViewport;

        if (parent.Parent is SplitNode grandparent)
        {
            if (ReferenceEquals(grandparent.First, parent))
                grandparent.First = targetTab;
            else
                grandparent.Second = targetTab;
            targetTab.Parent = grandparent;
        }
        else if (ownerViewport is not null)
        {
            ownerViewport.ReplaceRoot(targetTab);
        }
    }
}