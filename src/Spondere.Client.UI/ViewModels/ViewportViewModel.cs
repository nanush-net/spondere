using CommunityToolkit.Mvvm.ComponentModel;
using Lucide.Avalonia;
using Microsoft.Extensions.Logging;
using Spondere.Client.Services;
using Spondere.Client.UI.Layout;

namespace Spondere.Client.UI.ViewModels;

// A viewport groups all panes for one context (D-UI-002).
// Owns its layout tree root. The viewport is a tab in the center area.
//
// For stream viewports the viewport also owns the ProjectionViewModel for its
// stream: it creates the VM, assigns it to the projection pane's Content, and
// manages activation/deactivation. The projection VM is part of the viewport's
// ownership scope (layout tree + stream identity), not a shell concern.
public partial class ViewportViewModel : ObservableObject
{
    private readonly ProjectionService _projectionService;
    private readonly RunService _runService;
    private readonly ILoggerFactory _loggerFactory;

    public ViewportViewModel(ProjectionService projectionService, RunService runService, ILoggerFactory loggerFactory)
    {
        _projectionService = projectionService;
        _runService = runService;
        _loggerFactory = loggerFactory;
    }

    [ObservableProperty]
    private string _id = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string _title = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string _instanceName = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string _streamName = "";

    [ObservableProperty]
    private string _eventStreamId = "";

    [ObservableProperty]
    private string _instanceId = "";

    [ObservableProperty]
    private StreamStatus _streamStatus = StreamStatus.Idle;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private ViewportContext _context;

    [ObservableProperty]
    private LayoutNode _layout = null!;

    // The projection VM for this viewport's stream. Null for non-stream
    // viewports (instance settings, archetype) - those have no projection.
    public ProjectionViewModel? ProjectionVm { get; private set; }

    // Display name for the viewport tab, depends on context:
    // Stream -> StreamName, InstanceSettings -> InstanceName, Standalone -> Title
    public string DisplayName => Context switch
    {
        ViewportContext.Stream => StreamName,
        ViewportContext.Instance => InstanceName,
        ViewportContext.Archetype => Title,
        _ => Title
    };

    public LucideIconKind Icon => Context switch
    {
        ViewportContext.Stream          => LucideIconKind.EthernetPort,
        ViewportContext.Instance        => LucideIconKind.FileBox,
        ViewportContext.Archetype       => LucideIconKind.Box,
        ViewportContext.Catalog         => LucideIconKind.LayoutGrid,
        ViewportContext.Admin           => LucideIconKind.Settings,
        _                               => LucideIconKind.Dot
    };

    // Create the projection VM for this viewport's stream, assign it to the
    // projection pane's Content, and activate it. No-op for non-stream
    // viewports or when the layout has no projection pane.
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (Context != ViewportContext.Stream)
            return;

        PaneViewModel? projectionPane = FindProjectionPane(Layout);
        if (projectionPane is null)
            return;

        ProjectionViewModel projectionVm = new(
            _projectionService,
            _runService,
            EventStreamId,
            InstanceId,
            _loggerFactory.CreateLogger<ProjectionViewModel>());

        projectionPane.Content = projectionVm;
        ProjectionVm = projectionVm;

        await projectionVm.ActivateAsync(cancellationToken);
    }

    // Deactivate the projection VM and remove runtime tracking. Safe to
    // call when there is neither. The runtime is NOT stopped - a run may
    // continue in the background (D-UI-011, D-UI-012).
    public async Task DeactivateAsync(CancellationToken cancellationToken)
    {
        _runService.RemoveRuntime(EventStreamId);

        if (ProjectionVm is null)
            return;

        await ProjectionVm.DeactivateAsync(cancellationToken);
    }

    // Replaces the layout root. Called by LayoutCommands when a split
    // or collapse operation affects the root node.
    public void ReplaceRoot(LayoutNode newRoot)
    {
        newRoot.Parent = null;
        Layout = newRoot;
    }

    // Traverse the layout tree to find the projection pane.
    private static PaneViewModel? FindProjectionPane(LayoutNode node)
    {
        if (node is TabNode tab)
        {
            foreach (PaneViewModel pane in tab.Panes)
            {
                if (pane.Surface == SurfaceType.Projection)
                    return pane;
            }

            return null;
        }

        if (node is SplitNode split)
            return FindProjectionPane(split.First) ?? FindProjectionPane(split.Second);

        return null;
    }
}
