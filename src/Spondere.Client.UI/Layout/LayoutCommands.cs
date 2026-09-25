using Spondere.Client.UI.ViewModels;

namespace Spondere.Client.UI.Layout;

// Static operations on the layout tree. Called by TabNode commands.
// The tree root is reached by walking up the Parent chain from the source TabNode.
// These operations mutate the tree in place - the view reacts via observable properties.
//
// Each operation has a matching Can* predicate so the UI can grey out
// actions that are not currently possible. The predicates are the single
// source of truth for the guards - the operations use the same helpers.
public static class LayoutCommands
{
    // --- Predicates -------------------------------------------------------

    // A split extracts a pane into a new cell; a single-pane group has
    // nothing left to split off, so it is refused.
    public static bool CanSplit(TabNode sourceTab) => sourceTab.Panes.Count > 1;

    // Swap needs a directly adjacent sibling in the direction (parent split
    // with matching orientation, source on the near side).
    public static bool CanSwap(TabNode sourceTab, LayoutDirection direction)
        => sourceTab.Parent is { } parent && IsAdjacentInDirection(parent, sourceTab, direction);

    // Move Into needs any ancestor split with an adjacent cell in the direction.
    public static bool CanMoveInto(TabNode sourceTab, LayoutDirection direction)
        => TryFindMoveTarget(sourceTab, direction, out _, out _);

    // Tab Mode needs a parent split to collapse into its sibling.
    public static bool CanCollapse(TabNode sourceTab) => sourceTab.Parent is not null;

    // --- Operations -------------------------------------------------------

    // Extract pane from sourceTab, wrap source and new tab in a SplitNode.
    // paneGoesFirst: if true, pane goes to First slot (left/top); else Second (right/bottom).
    // ownerViewport: needed to replace the root when sourceTab is the layout root.
    public static void Split(TabNode sourceTab, PaneViewModel pane, SplitOrientation orientation, bool paneGoesFirst, ViewportViewModel? ownerViewport)
    {
        if (!CanSplit(sourceTab))
            return;

        SplitNode? originalParent = sourceTab.Parent;

        sourceTab.RemovePane(pane);

        TabNode newTab = new() { OwnerViewport = ownerViewport };
        newTab.Panes.Add(pane);
        newTab.ActivePane = pane;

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

    // Swap the source tab's position with the directly adjacent cell.
    public static void Swap(TabNode sourceTab, PaneViewModel pane, LayoutDirection direction)
    {
        if (sourceTab.Parent is not { } parent || !IsAdjacentInDirection(parent, sourceTab, direction))
            return;

        (parent.First, parent.Second) = (parent.Second, parent.First);
        parent.First.Parent = parent;
        parent.Second.Parent = parent;
    }

    // Move the pane into the tab group of the existing adjacent cell in the
    // given direction (unlike Split, which creates a new cell). If the source
    // group empties, it is removed and its own sibling is promoted - the
    // remaining cell of the source's split becomes a main node.
    public static void MoveInto(TabNode sourceTab, PaneViewModel pane, LayoutDirection direction, ViewportViewModel? ownerViewport)
    {
        if (!TryFindMoveTarget(sourceTab, direction, out _, out LayoutNode sibling))
            return;

        TabNode targetTab = LeadingLeaf(sibling);

        sourceTab.RemovePane(pane);
        targetTab.Panes.Add(pane);
        targetTab.ActivePane = pane;

        if (sourceTab.Panes.Count == 0)
            RemoveNode(sourceTab, ownerViewport);
    }

    // Collapse the split containing sourceTab back to tab mode.
    // The pane joins the sibling cell's leading tab group; the sibling
    // subtree replaces the split (or the root).
    public static void CollapseSplit(TabNode sourceTab, PaneViewModel pane, ViewportViewModel? ownerViewport)
    {
        if (sourceTab.Parent is not { } parent)
            return;

        TabNode targetTab = LeadingLeaf(SiblingOf(sourceTab));

        // Move the pane to the sibling, along with any remaining panes.
        sourceTab.Panes.Remove(pane);
        targetTab.Panes.Add(pane);
        targetTab.ActivePane = pane;

        foreach (PaneViewModel remaining in sourceTab.Panes.ToArray())
            targetTab.Panes.Add(remaining);
        sourceTab.Panes.Clear();

        // Ensure the surviving tab can become root if needed.
        targetTab.OwnerViewport = ownerViewport;

        RemoveNode(sourceTab, ownerViewport);
    }

    // --- Helpers ----------------------------------------------------------

    // True when current's sibling within parent lies in the given direction:
    // the parent split's orientation must match, and current must be on the
    // near side so the sibling is on the far (requested) side.
    private static bool IsAdjacentInDirection(SplitNode parent, LayoutNode current, LayoutDirection direction)
    {
        bool directionIsHorizontal = direction is LayoutDirection.Left or LayoutDirection.Right;
        if ((parent.Orientation == SplitOrientation.Horizontal) != directionIsHorizontal)
            return false;

        bool currentIsFirst = ReferenceEquals(parent.First, current);
        return direction is LayoutDirection.Left or LayoutDirection.Up
            ? !currentIsFirst
            : currentIsFirst;
    }

    // Walk up from sourceTab to the nearest ancestor split with an adjacent
    // cell in the given direction. Returns the split and the sibling subtree.
    private static bool TryFindMoveTarget(TabNode sourceTab, LayoutDirection direction, out SplitNode split, out LayoutNode sibling)
    {
        LayoutNode current = sourceTab;
        SplitNode? parent = sourceTab.Parent;

        while (parent is not null)
        {
            if (IsAdjacentInDirection(parent, current, direction))
            {
                split = parent;
                sibling = ReferenceEquals(parent.First, current) ? parent.Second : parent.First;
                return true;
            }

            current = parent;
            parent = parent.Parent;
        }

        split = null!;
        sibling = null!;
        return false;
    }

    // The other child of a node's parent split.
    private static LayoutNode SiblingOf(LayoutNode node)
    {
        SplitNode parent = node.Parent!;
        return ReferenceEquals(parent.First, node) ? parent.Second : parent.First;
    }

    // Remove a node from the tree and promote its own sibling into the freed
    // slot (or the root). Used when a cell empties via Move Into / Tab Mode.
    private static void RemoveNode(LayoutNode node, ViewportViewModel? ownerViewport)
    {
        if (node.Parent is not { } parent)
            return;

        PromoteSibling(parent, SiblingOf(node), ownerViewport);
    }

    // Resolve a node to the leading leaf tab group: descend First while the
    // node is a split. This is the geometrically adjacent cell on the far
    // side of a split subtree.
    private static TabNode LeadingLeaf(LayoutNode node)
    {
        while (node is SplitNode split)
            node = split.First;

        return (TabNode)node;
    }

    // Replace a split with one of its subtrees, in the grandparent or as the
    // root.
    private static void PromoteSibling(SplitNode split, LayoutNode sibling, ViewportViewModel? ownerViewport)
    {
        if (split.Parent is SplitNode grandparent)
        {
            if (ReferenceEquals(grandparent.First, split))
                grandparent.First = sibling;
            else
                grandparent.Second = sibling;
            sibling.Parent = grandparent;
        }
        else if (ownerViewport is not null)
        {
            ownerViewport.ReplaceRoot(sibling);
        }
    }
}
