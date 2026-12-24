using System.Text.Json;
using Spondere.Client.Config;
using Spondere.Core.Config;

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
/// <param name="Optional">Whether the member may be left unset.</param>
/// <param name="SelectOptions">The values a select member offers, in display order. Null unless the widget is Select.</param>
public sealed record EmbeddedFieldDto(
    string Key,
    string Widget,
    bool Optional,
    IReadOnlyList<string>? SelectOptions);

/// <summary>A graph's config surface on the wire.</summary>
public sealed record ConfigSurfaceDto(
    IReadOnlyList<ConfigInputDto> Inputs,
    IReadOnlyList<ConfigIssue> Issues);

/// <summary>The outcome of updating an instance's profile on the wire.</summary>
/// <remarks>The instance is the wire view, not the entity: the caller stamps the viewer's capabilities onto it.</remarks>
public sealed record UpdateProfileResult(
    bool Success,
    InstanceView? Instance,
    IReadOnlyList<ConfigIssue> Issues);

/// <summary>A stream's base and effective profiles on the wire.</summary>
public sealed record StreamConfigDto(
    Profile BaseProfile,
    Profile EffectiveProfile);
