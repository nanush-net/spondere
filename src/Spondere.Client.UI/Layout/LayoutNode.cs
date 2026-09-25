using CommunityToolkit.Mvvm.ComponentModel;

namespace Spondere.Client.UI.Layout;

// Abstract base for layout tree nodes. The tree is per-viewport:
// the root is owned by ViewportViewModel. Commands traverse via Parent.
public abstract partial class LayoutNode : ObservableObject
{
    [ObservableProperty]
    private SplitNode? _parent;

    // Raise IsRoot notification on TabNode when Parent changes.
    partial void OnParentChanged(SplitNode? value)
    {
        OnPropertyChanged(nameof(TabNode.IsRoot));
    }
}