using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Spondere.Client.Services;
using Spondere.Client.UI.Layout;
using Spondere.Core.Config;
using Spondere.Core.Events;

namespace Spondere.Client.UI.ViewModels;

// Roster view model - the sidebar's data source. Lists promoted instances
// and their streams from the server via EntityCreationService. No demo data.
//
// Commands are exposed as RelayCommands; MainWindowViewModel wires the
// OpenStreamRequested / CreateStreamRequested callbacks at construction
// time so the shell owns viewport lifecycle.
public partial class RosterViewModel : ObservableObject
{
    private readonly EntityCreationService _creationService;
    private readonly ILogger<RosterViewModel> _logger;

    public ObservableCollection<InstanceViewModel> Instances { get; } = [];

    // Callbacks set by MainWindowViewModel - the shell owns viewport lifecycle.
    public Action<StreamViewModel>? OpenStreamRequested;
    public Action<InstanceViewModel>? CreateStreamRequested;

    public RosterViewModel(EntityCreationService creationService, ILogger<RosterViewModel> logger)
    {
        _creationService = creationService;
        _logger = logger;
    }

    // Load promoted instances + their streams from the server.
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<Promoted> promoted = await _creationService.ListPromotedAsync(cancellationToken);

            Instances.Clear();

            foreach (Promoted entry in promoted)
            {
                InstanceViewModel instanceVm = new()
                {
                    Id = entry.InstanceRef,
                    Name = entry.Display.Name,
                    IsExpanded = false,
                    CreateStreamCommand = CreateStreamCommand,
                    OpenStreamCommand = OpenStreamCommand
                };

                // Load streams for this instance.
                IReadOnlyList<EventStream> streams = await _creationService.ListEventStreamsAsync(
                    entry.InstanceRef, cancellationToken);

                foreach (EventStream stream in streams)
                {
                    instanceVm.Streams.Add(new StreamViewModel
                    {
                        Id = stream.Id,
                        InstanceRef = stream.InstanceRef ?? string.Empty,
                        Name = stream.Name,
                        Status = StreamStatus.Idle
                    });
                }

                Instances.Add(instanceVm);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load roster from server.");
        }
    }

    // Add a stream to an instance's collection (called after server-side creation).
    public void AddStreamToInstance(InstanceViewModel instance, StreamViewModel stream)
    {
        instance.Streams.Add(stream);
        instance.IsExpanded = true;
    }

    [RelayCommand]
    private void OpenStream(StreamViewModel stream) => OpenStreamRequested?.Invoke(stream);

    [RelayCommand]
    private void CreateStream(InstanceViewModel instance) => CreateStreamRequested?.Invoke(instance);
}