using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Spondere.Client.Projections;
using Spondere.Client.Services;

namespace Spondere.Client.UI.ViewModels;

// The state-to-UI mapping for a projection. Subscribes to ProjectionService
// StateChanged, reads ProjectionState slots by name, and maps them to
// observable collections the chat view binds to. The UI never touches the
// engine, the bus, or the stores - the service is the only seam.
//
// Generic in structure (holds state, applies ProjectionChange) but chat-specific
// in its observable properties. For alpha the slot-name -> property mapping is
// code-defined; when projection authoring lands (D-ES-021) it becomes
// data-driven. Extracting the mapping is deferred until a second projection
// exists (YAGNI, open-closed).
public partial class ProjectionViewModel : ObservableObject
{
    private readonly ProjectionService _projectionService;
    private readonly RunService _runService;
    private readonly string _streamId;
    private readonly string _instanceId;
    private readonly ILogger<ProjectionViewModel> _logger;

    // The single display list: user messages, thinking traces, and assistant
    // messages merged and ordered by run (see OrderItems). Will move to a
    // generic primitive once projections are user-authored.
    public ObservableCollection<ChatMessageViewModel> Messages { get; } = [];

    [ObservableProperty]
    private string? _runStatus;

    [ObservableProperty]
    private string _inputText = "";

    [ObservableProperty]
    private bool _isRunning;

    // Wired to the trigger system: user input -> RunService -> trigger -> run.
    public ICommand SendCommand { get; }

    // Stops the active run. Visible while IsRunning.
    public ICommand StopCommand { get; }

    public ProjectionViewModel(
        ProjectionService projectionService,
        RunService runService,
        string streamId,
        string instanceId,
        ILogger<ProjectionViewModel> logger)
    {
        _projectionService = projectionService;
        _runService = runService;
        _streamId = streamId;
        _instanceId = instanceId;
        _logger = logger;
        SendCommand = new AsyncRelayCommand(OnSendAsync);
        StopCommand = new RelayCommand(OnStop);
    }

    public async Task ActivateAsync(CancellationToken cancellationToken)
    {
        _projectionService.StateChanged += OnStateChanged;
        await _projectionService.ActivateAsync(_streamId, cancellationToken);
    }

    public async Task DeactivateAsync(CancellationToken cancellationToken)
    {
        _projectionService.StateChanged -= OnStateChanged;
        await _projectionService.DeactivateAsync(_streamId, cancellationToken);
    }

    private void OnStateChanged(string streamId, ProjectionState state, ProjectionChange change)
    {
        if (streamId != _streamId)
            return;

        if (change.IsFull)
        {
            RebuildFromState(state);
            return;
        }

        ApplyIncrementalChange(state, change);
    }

    // Full refresh from state. Used on activate/catch-up (ProjectionChange.Full).
    private void RebuildFromState(ProjectionState state)
    {
        RunStatus = state.ValueSlots.TryGetValue("run_status", out object? rs) ? rs as string : null;
        IsRunning = RunStatus == "Running";

        RebuildOrderedList(state);
    }

    private void ApplyIncrementalChange(ProjectionState state, ProjectionChange change)
    {
        foreach (string slot in change.ChangedValueSlots)
        {
            if (slot == "run_status")
            {
                RunStatus = state.ValueSlots.TryGetValue("run_status", out object? rs) ? rs as string : null;
                IsRunning = RunStatus == "Running";
            }
        }

        bool hasAddedItems = false;

        foreach (ProjectionChange.CollectionChange collectionChange in change.ChangedCollectionSlots)
        {
            if (collectionChange.AddedItems.Count > 0)
                hasAddedItems = true;

            // Updated items (live tokens, status transitions): refresh in place
            // by reference. O(n), no reordering.
            foreach (CollectionItem updatedItem in collectionChange.UpdatedItems)
            {
                foreach (ChatMessageViewModel vm in Messages)
                {
                    if (ReferenceEquals(vm.Item, updatedItem))
                    {
                        vm.Refresh();
                        break;
                    }
                }
            }
        }

        // An assistant item is created at InferenceStarted - before the thinking
        // trace streams - so arrival order is not display order. Rebuild the
        // ordered list only when items are added, not on every token.
        if (hasAddedItems)
            RebuildOrderedList(state);
    }

    // Reorder Messages to match the merged run-grouped sequence. Existing
    // wrappers are reused so per-item UI state (e.g. a thinking trace the user
    // expanded) survives the reorder; only new items get a fresh wrapper.
    private void RebuildOrderedList(ProjectionState state)
    {
        Dictionary<CollectionItem, ChatMessageViewModel> existing = [];
        foreach (ChatMessageViewModel vm in Messages)
            existing[vm.Item] = vm;

        List<ChatMessageViewModel> ordered = [];
        foreach ((CollectionItem item, string role) in OrderItems(state))
        {
            if (!existing.TryGetValue(item, out ChatMessageViewModel? vm))
                vm = new ChatMessageViewModel(item, _projectionService) { Role = role };

            ordered.Add(vm);
        }

        Messages.Clear();
        foreach (ChatMessageViewModel vm in ordered)
            Messages.Add(vm);
    }

    // Merge the three item kinds into one ordered sequence. Items are grouped by
    // run (first-arrival order of run_id) and, within a run, ordered as:
    // user message, thinking traces, assistant message. Reasoning models emit
    // thinking before content, so this matches the real flow. Alpha heuristic:
    // run grouping is sufficient until loop grouping lands.
    private static List<(CollectionItem Item, string Role)> OrderItems(ProjectionState state)
    {
        List<CollectionItem> userMessages = state.CollectionSlots.GetValueOrDefault("user_messages") ?? [];
        List<CollectionItem> assistantMessages = state.CollectionSlots.GetValueOrDefault("assistant_messages") ?? [];
        List<CollectionItem> thinkingTraces = state.CollectionSlots.GetValueOrDefault("thinking_traces") ?? [];

        List<string?> runOrder = [];
        foreach (CollectionItem item in userMessages)
            TrackRun(runOrder, item.GetField("run_id") as string);
        foreach (CollectionItem item in thinkingTraces)
            TrackRun(runOrder, item.GetField("run_id") as string);
        foreach (CollectionItem item in assistantMessages)
            TrackRun(runOrder, item.GetField("run_id") as string);

        List<(CollectionItem, string)> ordered = [];

        foreach (string? runId in runOrder)
        {
            foreach (CollectionItem item in userMessages)
                if ((item.GetField("run_id") as string) == runId)
                    ordered.Add((item, "user"));

            foreach (CollectionItem item in thinkingTraces)
                if ((item.GetField("run_id") as string) == runId)
                    ordered.Add((item, "thinking"));

            foreach (CollectionItem item in assistantMessages)
                if ((item.GetField("run_id") as string) == runId)
                    ordered.Add((item, "assistant"));
        }

        return ordered;
    }

    private static void TrackRun(List<string?> runOrder, string? runId)
    {
        if (!runOrder.Contains(runId))
            runOrder.Add(runId);
    }

    // Send: start the runtime if not already running, then invoke the
    // trigger with the user's text as payload. The trigger fires the
    // entry node, which reads the payload as the user message.
    private async Task OnSendAsync()
    {
        string message = InputText;
        if (string.IsNullOrEmpty(message))
            return;

        // Start the runtime if not already running (first send for this stream).
        if (!_runService.IsRunning(_streamId))
        {
            RunStartResult result = await _runService.StartRunAsync(_streamId, _instanceId, CancellationToken.None);
            if (result.Status == RunStartStatus.Failed)
            {
                _logger.LogError("Failed to start run for stream {EventStreamId}: {Error}", _streamId, result.Error);
                return;
            }
        }

        // Clear the input field.
        InputText = "";

        // Invoke trigger with user's text as payload.
        _runService.InvokeTrigger(_streamId, message);
    }

    private void OnStop()
    {
        _runService.StopRun(_streamId, "User requested stop");
    }
}
