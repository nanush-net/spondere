using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Spondere.Client.UI.Layout;

namespace Spondere.Client.UI.ViewModels;

// Shell-level view model. Owns the viewport collection.
// Each viewport has its own layout tree - panes cannot cross viewport boundaries.
public partial class MainWindowViewModel : ObservableObject
{
    public ObservableCollection<ViewportViewModel> Viewports { get; } = [];

    [ObservableProperty]
    private ViewportViewModel? _activeViewport;

    [ObservableProperty]
    private RosterViewModel? _rosterViewModel;

    [ObservableProperty]
    private StatusBarViewModel? _statusBarViewModel;

    public MainWindowViewModel(RosterViewModel rosterViewModel, StatusBarViewModel statusBarViewModel)
    {
        _rosterViewModel = rosterViewModel;
        _statusBarViewModel = statusBarViewModel;

        ViewportViewModel chat1Viewport = CreateViewportViewModel("viewport-chat-1", "Chat 1", ViewportContext.Stream);
        chat1Viewport.Layout = CreateSplitLayout(chat1Viewport, "chat-1");

        ViewportViewModel chat2Viewport = CreateViewportViewModel("viewport-chat-2", "Chat 2", ViewportContext.Stream);
        chat2Viewport.Layout = CreateSplitLayout(chat2Viewport, "chat-2");

        ViewportViewModel chat3Viewport = CreateViewportViewModel("viewport-chat-3", "Chat 3 - Some Long Name", ViewportContext.Stream);
        chat3Viewport.Layout = CreateSplitLayout(chat3Viewport, "chat-3");

        Viewports.Add(chat1Viewport);
        Viewports.Add(chat2Viewport);
        Viewports.Add(chat3Viewport);
        ActiveViewport = chat1Viewport;
    }

    private static ViewportViewModel CreateViewportViewModel(string id, string title, ViewportContext viewportContext)
    {
        return new()
        {
            Id = id,
            Title = title,
            Context = viewportContext
        };
    }

    // Split layout matching the mockup: chat | config-over-graph
    private static SplitNode CreateSplitLayout(ViewportViewModel owner, string viewportId)
    {
        TabNode chatTab = CreateTabNode(owner, viewportId, "Chat", SurfaceType.Projection);
        TabNode configTab = CreateTabNode(owner, viewportId, "Config", SurfaceType.Config);
        TabNode graphTab = CreateTabNode(owner, viewportId, "Graph", SurfaceType.Graph);

        SplitNode rightSplit = CreateSplitNode(SplitOrientation.Vertical, configTab, graphTab, 0.7f);
        SplitNode root = CreateSplitNode(SplitOrientation.Horizontal, chatTab, rightSplit, 0.5f);

        return root;
    }

    private static SplitNode CreateSplitNode(SplitOrientation orientation, LayoutNode first, LayoutNode second, float proportions)
    {
        SplitNode split = new()
        {
            Orientation = orientation,
            First = first,
            Second = second,
            Proportion = proportions
        };

        first.Parent = split;
        second.Parent = split;

        return split;
    }

    private static TabNode CreateTabNode(ViewportViewModel owner, string viewportId, string title, SurfaceType surfaceType)
    {
        TabNode tabNode = new() { OwnerViewport = owner };
        tabNode.Panes.Add(new PaneViewModel
        {
            Id = $"pane-{viewportId}-{title.ToLower()}",
            Title = title,
            Surface = surfaceType
        });
        tabNode.ActivePane = tabNode.Panes[0];
        return tabNode;
    }
}
