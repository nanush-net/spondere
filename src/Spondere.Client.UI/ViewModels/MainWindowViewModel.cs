using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Microsoft.Extensions.Logging;
using Spondere.Client.Services;
using Spondere.Client.UI.Layout;
using Spondere.Core.Events;

namespace Spondere.Client.UI.ViewModels;

// Shell-level view model. Owns the viewport collection.
// Each viewport has its own layout tree - panes cannot cross viewport boundaries.
//
// Viewports are created dynamically: the roster requests stream opens or
// stream creation, and this view model builds the viewport with real
// identity from the server-backed entities. No demo data.
//
// The shell creates viewports and passes ProjectionService through, but does
// not own projection lifecycle - the viewport does.
public partial class MainWindowViewModel : ObservableObject
{
    private readonly EntityService _creationService;
    private readonly ProjectionService _projectionService;
    private readonly RunService _runService;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<MainWindowViewModel> _logger;

    public ObservableCollection<ViewportViewModel> Viewports { get; } = [];

    [ObservableProperty]
    private ViewportViewModel? _activeViewport;

    [ObservableProperty]
    private RosterViewModel? _rosterViewModel;

    [ObservableProperty]
    private StatusBarViewModel? _statusBarViewModel;

    public ICommand CloseViewportCommand { get; }

    public MainWindowViewModel(
        RosterViewModel rosterViewModel,
        StatusBarViewModel statusBarViewModel,
        EntityService creationService,
        ProjectionService projectionService,
        RunService runService,
        ILoggerFactory loggerFactory,
        ILogger<MainWindowViewModel> logger)
    {
        _rosterViewModel = rosterViewModel;
        _statusBarViewModel = statusBarViewModel;
        _creationService = creationService;
        _projectionService = projectionService;
        _runService = runService;
        _loggerFactory = loggerFactory;
        _logger = logger;
        CloseViewportCommand = new AsyncRelayCommand<ViewportViewModel>(CloseViewportAsync);

        // Wire roster callbacks - the shell owns viewport lifecycle.
        rosterViewModel.OpenStreamRequested = OpenStream;
        rosterViewModel.CreateStreamRequested = CreateStream;
    }

    // Fire-and-forget for alpha, same pattern as RosterViewModel.LoadAsync in
    // App.axaml.cs. Deactivates the projection before the viewport is dropped.
    private async Task CloseViewportAsync(ViewportViewModel? viewport)
    {
        if (viewport is null)
            return;

        await viewport.DeactivateAsync(CancellationToken.None);

        int index = Viewports.IndexOf(viewport);
        Viewports.Remove(viewport);

        if (ActiveViewport == viewport)
        {
            ActiveViewport = Viewports.Count > 0
                ? Viewports[Math.Clamp(index, 0, Viewports.Count - 1)]
                : null;
        }
    }

    // Open a viewport for an existing stream. If a viewport for this stream
    // already exists, focus it instead of creating a duplicate.
    private async void OpenStream(StreamViewModel stream)
    {
        ViewportViewModel? existing = Viewports.FirstOrDefault(v => v.EventStreamId == stream.Id);
        if (existing is not null)
        {
            ActiveViewport = existing;
            return;
        }

        // Find the instance name for the viewport header.
        string instanceName = string.Empty;
        if (RosterViewModel is not null)
        {
            InstanceViewModel? instance = RosterViewModel.Instances.FirstOrDefault(i => i.Id == stream.InstanceRef);
            if (instance is not null)
                instanceName = instance.Name;
        }

        ViewportViewModel viewport = CreateStreamViewport(stream.Id, stream.Name, instanceName, stream.InstanceRef);
        Viewports.Add(viewport);
        ActiveViewport = viewport;

        try
        {
            await viewport.InitializeAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize projection for stream {EventStreamId}.", stream.Id);
        }
    }

    // Create a new stream on the server, add it to the roster, and open a viewport.
    private async void CreateStream(InstanceViewModel instance)
    {
        try
        {
            // Auto-generate name: "Stream N" where N = count + 1.
            string name = $"Stream {instance.Streams.Count + 1}";

            EventStream stream = await _creationService.CreateEventStreamAsync(
                name,
                instanceRef: instance.Id,
                CancellationToken.None);

            StreamViewModel streamVm = new()
            {
                Id = stream.Id,
                InstanceRef = stream.InstanceRef ?? instance.Id,
                Name = stream.Name,
                Status = StreamStatus.Idle
            };

            RosterViewModel?.AddStreamToInstance(instance, streamVm);
            OpenStream(streamVm);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create stream for instance {InstanceId}.", instance.Id);
        }
    }

    private ViewportViewModel CreateStreamViewport(string eventStreamId, string streamName, string instanceName, string instanceId)
    {
        ViewportViewModel viewport = new(_projectionService, _runService, _loggerFactory)
        {
            Id = $"viewport-{eventStreamId}",
            Title = streamName,
            Context = ViewportContext.Stream,
            InstanceName = instanceName,
            InstanceId = instanceId,
            StreamName = streamName,
            EventStreamId = eventStreamId,
            StreamStatus = StreamStatus.Idle
        };
        viewport.Layout = CreateSplitLayout(viewport, eventStreamId);
        return viewport;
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
