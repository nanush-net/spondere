using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Spondere.Client.Projections;
using Spondere.Client.Services;

namespace Spondere.Client.UI.ViewModels;

// Wraps a projection CollectionItem with typed properties for the chat view.
// The item is the live state object; the VM is a read-only view over it. When
// the item changes (a live token appends, or a status update lands), the
// ProjectionViewModel calls Refresh - which re-reads the fields and raises
// PropertyChanged. O(1) per token. (D-ES-017)
public partial class ChatMessageViewModel : ObservableObject
{
    private readonly CollectionItem _item;
    private readonly ProjectionService _projectionService;
    private readonly ILogger<ChatMessageViewModel>? _logger;

    // Exposed for reference lookup in ProjectionViewModel.ApplyIncrementalChange.
    // Same assembly (Spondere.Client.UI), so internal is sufficient.
    internal CollectionItem Item => _item;

    public ChatMessageViewModel(CollectionItem item, ProjectionService projectionService, ILogger<ChatMessageViewModel>? logger = null)
    {
        _item = item;
        _projectionService = projectionService;
        _logger = logger;
        ToggleExpandedCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        Refresh();
    }

    [ObservableProperty]
    private string _role = "";

    // Role is assigned by the ProjectionViewModel after construction (object
    // initializer), so IsThinking is derived here rather than in the constructor.
    partial void OnRoleChanged(string value) => IsThinking = value == "thinking";

    [ObservableProperty]
    private string _content = "";

    [ObservableProperty]
    private string _status = "";

    [ObservableProperty]
    private bool _isStreaming;

    // Thinking-trace header label: "thinking" while tokens stream, "thought"
    // once the trace is done. Derived from IsStreaming.
    [ObservableProperty]
    private string _traceLabel = "thought";

    partial void OnIsStreamingChanged(bool value) => TraceLabel = value ? "thinking" : "thought";

    // True for thinking-trace items. Drives template selection in the chat view.
    [ObservableProperty]
    private bool _isThinking;

    // Thinking traces start collapsed. The user toggle owns this after that -
    // Refresh never overrides it, so the trace stays where the user left it.
    [ObservableProperty]
    private bool _isExpanded;

    // Flips the thinking-trace block between collapsed and expanded.
    public IRelayCommand ToggleExpandedCommand { get; }

    // Re-reads all fields from the underlying CollectionItem and raises
    // PropertyChanged for the typed properties.
    public void Refresh()
    {
        // Content: live_content (streaming) or content_ref resolved (final).
        // When status is Final and content_ref is set, fire-and-forget
        // resolution via ContentCache (usually a cache hit since the
        // projection engine pins content refs).
        string liveContent = _item.GetField("live_content") as string ?? "";
        string? contentRef = _item.GetField("content_ref") as string;

        if (!string.IsNullOrEmpty(liveContent))
        {
            Content = liveContent;
        }
        else if (!string.IsNullOrEmpty(contentRef))
        {
            // Placeholder while resolving; pops to resolved text on completion.
            Content = contentRef;
            _ = ResolveContentAsync(contentRef);
        }
        else
        {
            Content = "";
        }

        Status = _item.GetField("status") as string ?? "";
        IsStreaming = Status == "Streaming";
    }

    // Fire-and-forget: resolve content_ref via ContentCache. The content
    // is pinned by the projection engine, so this is usually a cache hit.
    // On miss, fetches from server. The raw ref shows briefly, then pops
    // to resolved text.
    private async Task ResolveContentAsync(string contentRef)
    {
        try
        {
            string? resolved = await _projectionService.ResolveContentAsync(contentRef, CancellationToken.None);
            if (resolved is not null)
                Content = resolved;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to resolve content ref {ContentRef}", contentRef);
        }
    }
}