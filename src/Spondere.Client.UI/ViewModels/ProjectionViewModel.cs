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

    // these will eventually move to generic primitive, once the projections move to user authored projections.
    public ObservableCollection<ChatMessageViewModel> Messages { get; } = [];
    public ObservableCollection<ChatMessageViewModel> ThinkingTraces { get; } = [];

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

        Messages.Clear();
        ThinkingTraces.Clear();

        // Alpha ordering: user_messages and assistant_messages are separate
        // slots. Interleave by index to match the event flow (user sends, then
        // assistant responds). Chat-specific, not a general ordering.
        List<CollectionItem> userMessages = state.CollectionSlots.GetValueOrDefault("user_messages") ?? [];
        List<CollectionItem> assistantMessages = state.CollectionSlots.GetValueOrDefault("assistant_messages") ?? [];

        int max = Math.Max(userMessages.Count, assistantMessages.Count);
        for (int i = 0; i < max; i++)
        {
            if (i < userMessages.Count)
                Messages.Add(new ChatMessageViewModel(userMessages[i], _projectionService) { Role = "user" });
            if (i < assistantMessages.Count)
                Messages.Add(new ChatMessageViewModel(assistantMessages[i], _projectionService) { Role = "assistant" });
        }

        foreach (CollectionItem item in state.CollectionSlots.GetValueOrDefault("thinking_traces") ?? [])
            ThinkingTraces.Add(new ChatMessageViewModel(item, _projectionService) { Role = "thinking" });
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

        foreach (ProjectionChange.CollectionChange collectionChange in change.ChangedCollectionSlots)
        {
            ObservableCollection<ChatMessageViewModel>? target = collectionChange.SlotName switch
            {
                "user_messages" or "assistant_messages" => Messages,
                "thinking_traces" => ThinkingTraces,
                _ => null
            };

            if (target is null)
                continue;

            foreach (CollectionItem item in collectionChange.AddedItems)
                target.Add(new ChatMessageViewModel(item, _projectionService) { Role = RoleForSlot(collectionChange.SlotName) });

            // Updated items: find the wrapper by reference, refresh it. O(1) per token.
            foreach (CollectionItem updatedItem in collectionChange.UpdatedItems)
            {
                foreach (ChatMessageViewModel vm in target)
                {
                    if (ReferenceEquals(vm.Item, updatedItem))
                    {
                        vm.Refresh();
                        break;
                    }
                }
            }
        }
    }

    private static string RoleForSlot(string slotName) => slotName switch
    {
        "user_messages" => "user",
        "assistant_messages" => "assistant",
        "thinking_traces" => "thinking",
        _ => "unknown"
    };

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
