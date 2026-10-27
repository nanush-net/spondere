using System.Text.Json;
using Spondere.Core.Config;
using Spondere.Core.Entities;

namespace Spondere.Client.Hubs;

/// <summary>One config-surfaced input on the wire.</summary>
/// <remarks>Crosses the SignalR boundary and serializes with the shared storage options.</remarks>
public sealed record ConfigInputDto(
    string Key,
    string NodeId,
    string NodeDisplayName,
    string InputName,
    string TypeName,
    TypeDefinitionDto TypeDefinition,
    bool Required,
    JsonElement? NodeDefaultValue,
    JsonElement? GraphDefaultValue,
    bool FixedValue,
    ControlBindingClaimDto? ControlBinding);

/// <summary>The projection input control that fires a config input's node.</summary>
/// <remarks>
/// Present when a control owns the node, so the input takes no value. Naming the projection and the control lets
/// the config page say what owns the field instead of showing an empty one.
/// </remarks>
public sealed record ControlBindingClaimDto(
    string ProjectionId,
    string ControlId);

/// <summary>A graph type's metadata on the wire.</summary>
/// <remarks>Surfacing is derived on the server from the two value-kind flags, so the browser reads the flags and never a separate surfacing choice.</remarks>
/// <param name="SupportsPool">Whether the type resolves from a pool.</param>
/// <param name="SupportsEmbedded">Whether the type accepts an embedded value.</param>
/// <param name="IsGraphOnly">Whether the type's value belongs to the graph alone, out of every profile's reach.</param>
/// <param name="Fields">The members of the type's embedded value, in display order. Empty when the type carries none.</param>
public sealed record TypeDefinitionDto(
    bool SupportsPool,
    bool SupportsEmbedded,
    bool IsGraphOnly,
    IReadOnlyList<EmbeddedFieldDto> Fields);

/// <summary>One member of a type's embedded value on the wire.</summary>
/// <param name="Key">The member's storage key, already in the wire's naming form.</param>
/// <param name="Widget">How the member's value is entered.</param>
public sealed record EmbeddedFieldDto(
    string Key,
    string Widget);

/// <summary>A graph's config surface on the wire.</summary>
public sealed record ConfigSurfaceDto(
    IReadOnlyList<ConfigInputDto> Inputs,
    IReadOnlyList<ConfigIssueDto> Issues);

/// <summary>One config issue on the wire.</summary>
public sealed record ConfigIssueDto(
    string Key,
    string IssueType,
    string Message);

/// <summary>The outcome of updating an instance's profile.</summary>
public sealed record UpdateProfileResult(
    bool Success,
    Instance? Instance,
    IReadOnlyList<ConfigIssueDto> Issues)
{
    /// <summary>Creates the result for a valid profile.</summary>
    /// <param name="instance">The saved instance.</param>
    /// <returns>A successful result carrying the instance and no issue. Never null.</returns>
    public static UpdateProfileResult Updated(Instance instance) => new(true, instance, []);

    /// <summary>Creates the result for an invalid profile that was saved anyway.</summary>
    /// <remarks>The issues surface in the form.</remarks>
    /// <param name="instance">The saved instance.</param>
    /// <param name="issues">The issues found.</param>
    /// <returns>An unsuccessful result carrying the instance and the issues. Never null.</returns>
    public static UpdateProfileResult Invalid(Instance instance, IReadOnlyList<ConfigIssueDto> issues) =>
        new(false, instance, issues);

    /// <summary>Creates the result for an update that saved nothing.</summary>
    /// <remarks>The instance or its archetype could not be resolved, so there was nothing to persist. The instance stays null, unlike the invalid case.</remarks>
    /// <param name="issues">The issues found.</param>
    /// <returns>An unsuccessful result carrying no instance and the issues. Never null.</returns>
    public static UpdateProfileResult WithIssues(IReadOnlyList<ConfigIssueDto> issues) => new(false, null, issues);
}

/// <summary>One config override recorded on a stream's tape.</summary>
public sealed record ConfigOverrideDto(
    long Seq,
    string Key,
    JsonElement? OldValue,
    JsonElement? NewValue,
    ConfigSource? Source);

/// <summary>The effective config state of a stream.</summary>
public sealed record StreamConfigDto(
    Profile BaseProfile,
    IReadOnlyList<ConfigOverrideDto> Overrides,
    Profile EffectiveProfile);
