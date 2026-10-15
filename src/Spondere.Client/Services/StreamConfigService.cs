using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Client.Hubs;
using Spondere.Core.Config;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services;

// Owns stream config: writes ConfigChanged events to the stream tape and
// reconstructs the effective Profile from the instance's base Profile plus
// applied overrides (D-CS-023/D-CS-024: current state = profile + events).
// Writes go directly through IEventStreamStore, not the EventBus - config
// overrides are user-initiated, not engine emissions; the pane refetches
// after a write. The Instance Profile is never mutated by stream edits.
public sealed class StreamConfigService
{
    private readonly IEventStreamStore _eventStreamStore;
    private readonly EntityService _entityService;
    private readonly ConfigService _configService;
    private readonly ILogger<StreamConfigService> _logger;

    internal StreamConfigService(
        IEventStreamStore eventStreamStore,
        EntityService entityService,
        ConfigService configService,
        ILogger<StreamConfigService> logger)
    {
        _eventStreamStore = eventStreamStore;
        _entityService = entityService;
        _configService = configService;
        _logger = logger;
    }

    // Write a ConfigChanged event to the stream tape. Stream-level (runId null):
    // the override applies across all runs on the stream, not to a specific run.
    public async Task ApplyConfigOverrideAsync(
        string eventStreamId,
        string configKey,
        object? oldValue,
        object? newValue,
        CancellationToken cancellationToken)
    {
        EventEnvelope envelope = new(
            StructuralEventTypes.ConfigChanged,
            EventEnvelope.CurrentSchemaVersion,
            DateTimeOffset.UtcNow,
            runId: null,
            parentRunId: null,
            nodeId: null,
            nodeType: null,
            loopContext: null,
            seq: null,
            data: new { config_key = configKey, old_value = oldValue, new_value = newValue });

        await _eventStreamStore.AppendAsync(eventStreamId, envelope, cancellationToken);
        _logger.LogInformation("Applied config override {ConfigKey} to stream {EventStreamId}", configKey, eventStreamId);
    }

    // Reconstruct the effective Profile: the instance's base Profile plus every
    // ConfigChanged override on the stream tape, applied in tape order. A pure
    // function of (base profile, overrides) - the seam RunService calls at run
    // start (D-CS-023).
    public async Task<Profile> ReconstructEffectiveProfileAsync(
        string eventStreamId,
        Profile baseProfile,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<ConfigOverrideDto> overrides = await ReadOverridesAsync(eventStreamId, cancellationToken);
        return ApplyOverrides(baseProfile, overrides);
    }

    // Current stream config state for the UI: base profile + overrides + effective.
    public async Task<StreamConfigDto> GetStreamConfigAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        Instance instance = await ResolveStreamInstanceAsync(eventStreamId, cancellationToken);

        IReadOnlyList<ConfigOverrideDto> overrides = await ReadOverridesAsync(eventStreamId, cancellationToken);
        Profile effective = ApplyOverrides(instance.Profile, overrides);

        return new StreamConfigDto(instance.Profile, overrides, effective);
    }

    // Read-only structural validation of a stream's effective profile (base +
    // overrides). The stream header warns when this differs from the instance
    // profile - an override can introduce or clear an issue. Structural only
    // (ConfigValidator); pool validation needs a runtime context and is not here.
    public async Task<IReadOnlyList<ConfigIssueDto>> ValidateEffectiveProfileAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        Instance instance = await ResolveStreamInstanceAsync(eventStreamId, cancellationToken);

        IReadOnlyList<ConfigOverrideDto> overrides = await ReadOverridesAsync(eventStreamId, cancellationToken);
        Profile effective = ApplyOverrides(instance.Profile, overrides);

        return await _configService.ValidateProfileAsync(instance.Id, effective, cancellationToken);
    }

    // Resolve the instance backing a stream: the stream's instance reference,
    // then that instance. Both are required stream config inputs, so a missing
    // one is a broken reference, not expected data.
    private async Task<Instance> ResolveStreamInstanceAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        EventStream? stream = await _entityService.GetEventStreamAsync(eventStreamId, cancellationToken);
        if (stream is null)
            throw new InvalidOperationException($"Event stream '{eventStreamId}' not found.");

        if (stream.InstanceRef is null)
            throw new InvalidOperationException($"Event stream '{eventStreamId}' has no instance reference.");

        Instance? instance = await _entityService.GetInstanceAsync(stream.InstanceRef, cancellationToken);
        if (instance is null)
            throw new InvalidOperationException($"Instance '{stream.InstanceRef}' not found.");

        return instance;
    }

    // Fold the overrides onto the base profile. A null new_value removes the key
    // (override to "not set"); otherwise the entry keeps its source (FreeForm for
    // a key the profile never had) and carries the new value.
    private static Profile ApplyOverrides(Profile baseProfile, IReadOnlyList<ConfigOverrideDto> overrides)
    {
        Dictionary<string, ConfigEntry> values = new(baseProfile.Values);

        foreach (ConfigOverrideDto overrideDto in overrides)
        {
            if (overrideDto.NewValue is not { } newValue || newValue.ValueKind == JsonValueKind.Null)
            {
                values.Remove(overrideDto.Key);
                continue;
            }

            ConfigSource source = values.TryGetValue(overrideDto.Key, out ConfigEntry? existing)
                ? existing.Source
                : ConfigSource.FreeForm;

            values[overrideDto.Key] = new ConfigEntry(source, newValue);
        }

        return new Profile(values);
    }

    // Read the ConfigChanged events from the stream tape as typed DTOs, in tape order.
    private async Task<IReadOnlyList<ConfigOverrideDto>> ReadOverridesAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = await _eventStreamStore.ReadAllAsync(eventStreamId, cancellationToken);

        List<ConfigOverrideDto> overrides = [];

        foreach (string line in lines)
        {
            EventEnvelope? envelope = JsonSerializer.Deserialize<EventEnvelope>(line, SpondereJson.Options);
            if (envelope is null || envelope.Type != StructuralEventTypes.ConfigChanged)
                continue;

            if (envelope.Data is not JsonElement data)
                continue;

            if (!data.TryGetProperty("config_key", out JsonElement keyElement) || keyElement.GetString() is not { } key)
                continue;

            JsonElement? oldValue = data.TryGetProperty("old_value", out JsonElement oldElement) ? oldElement : null;
            JsonElement? newValue = data.TryGetProperty("new_value", out JsonElement newElement) ? newElement : null;

            overrides.Add(new ConfigOverrideDto(envelope.Seq ?? 0, key, oldValue, newValue));
        }

        return overrides;
    }
}
