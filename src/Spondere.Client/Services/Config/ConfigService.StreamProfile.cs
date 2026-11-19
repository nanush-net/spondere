using System.Text.Json;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Config;
using Spondere.Core.Config;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Config;

public sealed partial class ConfigService // Stream Profile
{
    /// <summary>Reconstructs a stream's effective profile.</summary>
    /// <remarks>A pure function of the base profile and the recorded overrides, so a run can call it at start.</remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="baseProfile">The instance's base profile.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The base profile with every override applied in tape order. Never null.</returns>
    internal async Task<Profile> BuildStreamEffectiveProfileAsync(
        string eventStreamId,
        Profile baseProfile,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<ConfigOverride> overrides = await ReadOverridesAsync(eventStreamId, cancellationToken);
        return ApplyStreamOverridesToProfile(baseProfile, overrides);
    }

    /// <summary>Apply the recorded event stream overrides onto the base profile to create a stream effective profile.</summary>
    /// <remarks>An override whose new value is null removes the key, which records the value as not set. A new key keeps the free-form source.</remarks>
    /// <param name="baseProfile">The profile to start from.</param>
    /// <param name="overrides">The overrides to apply, in tape order.</param>
    /// <returns>The profile with every override applied. Never null.</returns>
    private static Profile ApplyStreamOverridesToProfile(Profile baseProfile, IReadOnlyList<ConfigOverride> overrides)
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
