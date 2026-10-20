using Spondere.Abstractions.Projections;

namespace Spondere.Client.Projections;

/// <summary>Resolves a projection id to its definition and to the controls it declares.</summary>
/// <remarks>
/// The single owner of the projection id vocabulary: an archetype names projections by id, and this registry is
/// the one place that turns an id into a definition. The projection service resolves a stream's declared
/// projections through it, and the hub resolves control descriptors through it for validation.
/// Controls are declared by the projection artifact itself and aggregated here, so the descriptor list a
/// validation check reads is the same list the engine runs against.
/// A definition is built per stream, so a definition request carries the stream id. Control descriptors do not
/// depend on a stream, so they resolve without one.
/// </remarks>
public sealed class ProjectionDefinitionRegistry
{
    private readonly Dictionary<string, Entry> _entries = [];

    /// <summary>Registers a projection.</summary>
    /// <param name="projectionId">The projection's stable identifier.</param>
    /// <param name="displayName">The projection's display label. Does not depend on a stream.</param>
    /// <param name="createDefinition">Builds the projection's definition for a stream.</param>
    /// <param name="controls">The controls the projection declares.</param>
    internal void Register(
        string projectionId,
        string displayName,
        Func<string, ProjectionDefinition> createDefinition,
        IReadOnlyList<ProjectionControlDescriptor> controls)
    {
        _entries[projectionId] = new Entry(displayName, createDefinition, controls);
    }

    /// <summary>Reports whether a projection id is registered.</summary>
    /// <param name="projectionId">The projection id to look for.</param>
    /// <returns>True when the id is registered; false otherwise.</returns>
    internal bool IsRegistered(string projectionId) => _entries.ContainsKey(projectionId);

    /// <summary>Builds a registered projection's definition for a stream.</summary>
    /// <param name="projectionId">The projection's stable identifier.</param>
    /// <param name="eventStreamId">Id of the stream the projection runs on.</param>
    /// <returns>The projection's definition. Never null.</returns>
    /// <exception cref="KeyNotFoundException"><paramref name="projectionId"/> is not registered.</exception>
    internal ProjectionDefinition Create(string projectionId, string eventStreamId)
    {
        if (!_entries.TryGetValue(projectionId, out Entry? entry))
            throw new KeyNotFoundException($"Projection '{projectionId}' is not registered.");

        return entry.CreateDefinition(eventStreamId);
    }

    /// <summary>Gets the controls each registered projection declares.</summary>
    /// <returns>The control descriptors keyed by projection id. Never null.</returns>
    internal IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>> GetControlsByProjectionId()
    {
        Dictionary<string, IReadOnlyList<ProjectionControlDescriptor>> controlsByProjectionId = [];
        foreach (KeyValuePair<string, Entry> entry in _entries)
            controlsByProjectionId[entry.Key] = entry.Value.Controls;

        return controlsByProjectionId;
    }

    /// <summary>Gets the display label of every registered projection.</summary>
    /// <remarks>The label does not depend on a stream, so it is read from the registration rather than from a built definition.</remarks>
    /// <returns>The display labels keyed by projection id. Never null.</returns>
    internal IReadOnlyDictionary<string, string> GetDisplayNamesByProjectionId()
    {
        Dictionary<string, string> displayNamesByProjectionId = [];
        foreach (KeyValuePair<string, Entry> entry in _entries)
            displayNamesByProjectionId[entry.Key] = entry.Value.DisplayName;

        return displayNamesByProjectionId;
    }

    private sealed record Entry(
        string DisplayName,
        Func<string, ProjectionDefinition> CreateDefinition,
        IReadOnlyList<ProjectionControlDescriptor> Controls);
}
