using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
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

    public ICommand CloseViewportCommand { get; }

    public MainWindowViewModel(RosterViewModel rosterViewModel, StatusBarViewModel statusBarViewModel)
    {
        _rosterViewModel = rosterViewModel;
        _statusBarViewModel = statusBarViewModel;
        CloseViewportCommand = new RelayCommand<ViewportViewModel>(CloseViewport);

        ViewportViewModel chat1Viewport = CreateViewportViewModel("viewport-chat-1", "Chat 1", ViewportContext.Stream);
        chat1Viewport.InstanceName = "Doc Writer";
        chat1Viewport.StreamName = "Draft chapter 4";
        chat1Viewport.StreamId = "strm-001";
        chat1Viewport.StreamStatus = StreamStatus.Running;
        chat1Viewport.Layout = CreateSplitLayout(chat1Viewport, "chat-1");

        ViewportViewModel chat2Viewport = CreateViewportViewModel("viewport-chat-2", "Chat 2", ViewportContext.Stream);
        chat2Viewport.InstanceName = "Doc Writer";
        chat2Viewport.StreamName = "Review pass";
        chat2Viewport.StreamId = "strm-002";
        chat2Viewport.StreamStatus = StreamStatus.Idle;
        chat2Viewport.Layout = CreateSplitLayout(chat2Viewport, "chat-2");

        ViewportViewModel chat3Viewport = CreateViewportViewModel("viewport-chat-3", "Chat 3 - Research planning session", ViewportContext.Stream);
        chat3Viewport.InstanceName = "Research Scout";
        chat3Viewport.StreamName = "Research planning session";
        chat3Viewport.StreamId = "strm-003";
        chat3Viewport.StreamStatus = StreamStatus.Hitl;
        chat3Viewport.Layout = CreateSplitLayout(chat3Viewport, "chat-3");

        Viewports.Add(chat1Viewport);
        Viewports.Add(chat2Viewport);
        Viewports.Add(chat3Viewport);
        ActiveViewport = chat1Viewport;
    }

    private void CloseViewport(ViewportViewModel? viewport)
    {
        if (viewport is null)
            return;

        int index = Viewports.IndexOf(viewport);
        Viewports.Remove(viewport);

        if (ActiveViewport == viewport)
        {
            ActiveViewport = Viewports.Count > 0
                ? Viewports[Math.Clamp(index, 0, Viewports.Count - 1)]
                : null;
        }
    }

    private static ViewportViewModel CreateViewportViewModel(string id, string title, ViewportContext viewportContext)
    {
        return new()
        {
            Id = id,
            Title = title,
            Context = viewportContext,
        };
    }

    // Split layout matching the mockup: chat | config-over-graph
    private static SplitNode CreateSplitLayout(ViewportViewModel owner, string viewportId)
    {
        TabNode chatTab = CreateTabNode(owner, viewportId, "Chat", SurfaceType.Projection, LucideIconKind.MessageSquare);
        TabNode configTab = CreateTabNode(owner, viewportId, "Config", SurfaceType.Config, LucideIconKind.Settings);
        TabNode graphTab = CreateTabNode(owner, viewportId, "Graph", SurfaceType.Graph, LucideIconKind.Share2);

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

    private static TabNode CreateTabNode(ViewportViewModel owner, string viewportId, string title, SurfaceType surfaceType, LucideIconKind icon)
    {
        TabNode tabNode = new() { OwnerViewport = owner };
        PaneViewModel pane = new()
        {
            Id = $"pane-{viewportId}-{title.ToLower()}",
            Title = title,
            Surface = surfaceType,
            Icon = icon
        };
        tabNode.Panes.Add(pane);
        tabNode.ActivePane = pane;
        return tabNode;
    }
}
