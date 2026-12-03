using Spondere.Abstractions.Events;
using Spondere.Client.Config;
using Spondere.Client.Hubs;
using Spondere.Core.Config;
using Spondere.Core.Entities;

namespace Spondere.Client.Services.Config;

using EDF = Spondere.Abstractions.Events.EventDataFields;

public sealed partial class ConfigService // Stream Config
{
    /// <summary>Records a config override on to the Event Stream.</summary>
    /// <remarks>
    /// The override is stream-level, so it applies to every run on the stream rather than to one run.
    /// The source travels with the value because a type that supports both a pool and an embedded value
    /// resolves through the source the override names, and a stream can switch that choice.
    /// The write goes through the stream's bus, which persists it and then notifies subscribers, so a live runtime
    /// re-resolves the config the override changes.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="configKey">The config key the override applies to.</param>
    /// <param name="oldValue">The previous value, or null.</param>
    /// <param name="newValue">The new value, or null.</param>
    /// <param name="source">The source the override resolves through, or null to keep the existing entry's source.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task RecordConfigOverrideEventAsync(
        string eventStreamId,
        string configKey,
        object? oldValue,
        object? newValue,
        ConfigSource? source,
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
            data: new Dictionary<string, object?>()
            {
                [EDF.ConfigKey] = configKey,
                [EDF.OldValue] = oldValue,
                [EDF.NewValue] = newValue,
                [EDF.Source] = source?.ToString()
            },
            contentInfos: null);

        await _busRegistry.GetOrCreate(eventStreamId).AppendAsync(envelope, cancellationToken);
        _logger.LogInformation("Applied config override {ConfigKey} to stream {EventStreamId}", configKey, eventStreamId);
    }

    /// <summary>Gets a stream's base Instance profile</summary>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The stream's base profile. Never null.</returns>
    /// <exception cref="InvalidOperationException">The stream, its instance reference, or its instance was not found.</exception>
    public async Task<Profile> GetStreamBaseProfileAsync(string eventStreamId, CancellationToken cancellationToken)
        => (await GetStreamInstanceAsync(eventStreamId, cancellationToken)).Profile;

    /// <summary>Gets a stream's effective profile: the base profile with every recorded override applied.</summary>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The stream's effective profile. Never null.</returns>
    /// <exception cref="InvalidOperationException">The stream, its instance reference, or its instance was not found.</exception>
    public async Task<Profile> GetStreamEffectiveProfileAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        Instance instance = await GetStreamInstanceAsync(eventStreamId, cancellationToken);
        return await BuildStreamEffectiveProfileAsync(eventStreamId, instance.Profile, cancellationToken);
    }

    /// <summary>Validates a stream's effective profile.</summary>
    /// <remarks>
    /// Checks the effective profile's shape and that every pool-resolved input has at least one pool. An
    /// override can introduce or clear an issue, so the result can differ from the instance's stored profile.
    /// Pool membership is checked at resolution, where the reference is known.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The issues found. Empty when the profile is valid. Never null.</returns>
    /// <exception cref="InvalidOperationException">The stream, its instance reference, or its instance was not found.</exception>
    public async Task<IReadOnlyList<ConfigIssue>> ValidateEffectiveProfileAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        Instance instance = await GetStreamInstanceAsync(eventStreamId, cancellationToken);
        Archetype? archetype = await _entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
        if (archetype is null)
            return [ArchetypeNotFoundIssue(instance.ArchetypeRef)];

        Profile effectiveProfile = await BuildStreamEffectiveProfileAsync(eventStreamId, instance.Profile, cancellationToken);
        return await ValidateProfileAsync(archetype, effectiveProfile, cancellationToken);
    }

    /// <summary>Gets the instance a stream runs.</summary>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The stream's instance. Never null.</returns>
    /// <exception cref="InvalidOperationException">The stream was not found, the stream has no instance reference, or the instance was not found.</exception>
    internal async Task<Instance> GetStreamInstanceAsync(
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
}
