using System.Text.Json;
using Spondere.Abstractions.Events;
using Spondere.Client.Config;
using Spondere.Client.Events;
using Spondere.Client.Hubs;
using Spondere.Client.Services.Entities;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Config;

/// <summary>Owns a stream's config overrides and the effective profile they produce.</summary>
/// <remarks>
/// An override is recorded on the stream's tape as a config-changed event, and the effective profile is the
/// instance's base profile with every recorded override applied in tape order.
/// An override is published on the stream's bus rather than written to the store directly, so the live runtime
/// hears it and re-resolves. A stream edit never mutates the instance's profile.
/// </remarks>
public sealed class StreamConfigService
{
    private readonly IEventStreamStore _eventStreamStore;
    private readonly EventBusRegistry _busRegistry;
    private readonly EntityService _entityService;
    private readonly ConfigService _configService;
    private readonly ILogger<StreamConfigService> _logger;

    internal StreamConfigService(
        IEventStreamStore eventStreamStore,
        EventBusRegistry busRegistry,
        EntityService entityService,
        ConfigService configService,
        ILogger<StreamConfigService> logger)
    {
        _eventStreamStore = eventStreamStore;
        _busRegistry = busRegistry;
        _entityService = entityService;
        _configService = configService;
        _logger = logger;
    }

    /// <summary>Records a config override on a stream's tape.</summary>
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
    public async Task ApplyConfigOverrideAsync(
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
            data: new
            {
                config_key = configKey,
                old_value = oldValue,
                new_value = newValue,
                source = source?.ToString()
            });

        await _busRegistry.GetOrCreate(eventStreamId).AppendAsync(envelope, cancellationToken);
        _logger.LogInformation("Applied config override {ConfigKey} to stream {EventStreamId}", configKey, eventStreamId);
    }

    /// <summary>Reconstructs a stream's effective profile.</summary>
    /// <remarks>A pure function of the base profile and the recorded overrides, so a run can call it at start.</remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="baseProfile">The instance's base profile.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The base profile with every override applied in tape order. Never null.</returns>
    public async Task<Profile> BuildStreamEffectiveProfileAsync(
        string eventStreamId,
        Profile baseProfile,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<ConfigOverride> overrides = await ReadOverridesAsync(eventStreamId, cancellationToken);
        return ApplyOverrides(baseProfile, overrides);
    }

    /// <summary>Gets a stream's config for display.</summary>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The base profile, the recorded overrides, and the effective profile. Never null.</returns>
    /// <exception cref="InvalidOperationException">The stream, its instance reference, or its instance was not found.</exception>
    public async Task<StreamConfigDto> GetStreamConfigAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        Instance instance = await ResolveStreamInstanceAsync(eventStreamId, cancellationToken);

        IReadOnlyList<ConfigOverride> overrides = await ReadOverridesAsync(eventStreamId, cancellationToken);
        Profile effective = ApplyOverrides(instance.Profile, overrides);

        return new StreamConfigDto(instance.Profile, overrides, effective);
    }

    /// <summary>Validates a stream's effective profile.</summary>
    /// <remarks>
    /// Structural validation only. An override can introduce or clear an issue, so the result can differ from
    /// the instance's stored profile. Pool validation needs a runtime pool context and is not part of this.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The issues found. Empty when the profile is valid. Never null.</returns>
    /// <exception cref="InvalidOperationException">The stream, its instance reference, or its instance was not found.</exception>
    public async Task<IReadOnlyList<ConfigIssueDto>> ValidateEffectiveProfileAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        Instance instance = await ResolveStreamInstanceAsync(eventStreamId, cancellationToken);

        IReadOnlyList<ConfigOverride> overrides = await ReadOverridesAsync(eventStreamId, cancellationToken);
        Profile effective = ApplyOverrides(instance.Profile, overrides);

        return await _configService.ValidateProfileAsync(instance.Id, effective, cancellationToken);
    }

    /// <summary>Resolves the instance a stream runs.</summary>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The stream's instance. Never null.</returns>
    /// <exception cref="InvalidOperationException">The stream was not found, the stream has no instance reference, or the instance was not found.</exception>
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

    /// <summary>Folds the recorded overrides onto a base profile.</summary>
    /// <remarks>An override whose new value is null removes the key, which records the value as not set. A new key keeps the free-form source.</remarks>
    /// <param name="baseProfile">The profile to start from.</param>
    /// <param name="overrides">The overrides to apply, in tape order.</param>
    /// <returns>The profile with every override applied. Never null.</returns>
    private static Profile ApplyOverrides(Profile baseProfile, IReadOnlyList<ConfigOverride> overrides)
    {
        Dictionary<string, ConfigEntry> values = new(baseProfile.Values);

        foreach (ConfigOverride configOverride in overrides)
        {
            if (configOverride.NewValue is not { } newValue || newValue.ValueKind == JsonValueKind.Null)
            {
                values.Remove(configOverride.Key);
                continue;
            }

            ConfigSource source = configOverride.Source
                ?? (values.TryGetValue(configOverride.Key, out ConfigEntry? existing)
                    ? existing.Source
                    : ConfigSource.Embedded);

            values[configOverride.Key] = new ConfigEntry(source, newValue);
        }

        return new Profile(values);
    }

    /// <summary>Reads the source an override resolves through.</summary>
    /// <remarks>An override recorded before the source travelled with the event carries none, so the entry keeps the source it already had.</remarks>
    /// <param name="data">The event's data payload.</param>
    /// <returns>The named source, or null when the event names none or names an unknown one.</returns>
    private static ConfigSource? ReadSource(JsonElement data)
    {
        if (!data.TryGetProperty("source", out JsonElement element)
            || element.ValueKind != JsonValueKind.String)
            return null;

        return Enum.TryParse(element.GetString(), out ConfigSource source) ? source : null;
    }

    /// <summary>Reads a stream's recorded config overrides.</summary>
    /// <remarks>Reads every config-changed event from the tape in tape order. A line that is not a config change, or that carries no config key, is skipped.</remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The overrides in tape order. Empty when none were recorded. Never null.</returns>
    private async Task<IReadOnlyList<ConfigOverride>> ReadOverridesAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = await _eventStreamStore.ReadAllAsync(eventStreamId, cancellationToken);

        List<ConfigOverride> overrides = [];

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
            ConfigSource? source = ReadSource(data);

            overrides.Add(new ConfigOverride(envelope.Seq ?? 0, key, oldValue, newValue, source));
        }

        return overrides;
    }
}
