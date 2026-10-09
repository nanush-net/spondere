using System.Text.Json;
using Spondere.Core.Config;

namespace Spondere.Client.Hubs;

// Wire DTOs for the config surface, pool entries, instance profile updates,
// and stream config. Positional records, matching HubDtos.cs - these cross
// the SignalR boundary and serialize with SpondereJson.Options (snake_case).
public sealed record ConfigInputDto(
    string Key,
    string NodeId,
    string NodeDisplayName,
    string InputName,
    string TypeName,
    TypeDefinitionDto TypeDefinition,
    bool Required,
    JsonElement? NodeDefaultValue,
    JsonElement? GraphDefaultValue);

public sealed record TypeDefinitionDto(
    string Surfacing,              // "Auto" | "Authored"
    bool SupportsPool,
    bool SupportsFreeForm,
    string? PoolName,
    string? Widget);               // "TextBox" | "MdBox" | null

public sealed record ConfigSurfaceDto(
    IReadOnlyList<ConfigInputDto> Inputs,
    IReadOnlyList<ConfigIssueDto> Issues);

public sealed record ConfigIssueDto(
    string Key,
    string IssueType,
    string Message);

public sealed record PoolEntryDto(
    string Id,
    IReadOnlyDictionary<string, string>? Properties);

public sealed record UpdateProfileResult(
    bool Success,
    Instance? Instance,
    IReadOnlyList<ConfigIssueDto> Issues)
{
    // Valid profile: saved, no issues.
    public static UpdateProfileResult Updated(Instance instance) => new(true, instance, []);

    // Invalid profile: saved anyway (D-CS-053). The issues surface in the form.
    public static UpdateProfileResult Invalid(Instance instance, IReadOnlyList<ConfigIssueDto> issues) =>
        new(false, instance, issues);

    // Not saved: the instance or archetype could not be resolved, so there is
    // nothing to persist. Distinct from Invalid - Instance stays null.
    public static UpdateProfileResult WithIssues(IReadOnlyList<ConfigIssueDto> issues) => new(false, null, issues);
}

// Stream config: one override event on the tape.
public sealed record ConfigOverrideDto(
    long Seq,
    string Key,
    JsonElement? OldValue,
    JsonElement? NewValue);

// Stream config: the effective state for a stream.
public sealed record StreamConfigDto(
    Profile BaseProfile,           // from the instance
    IReadOnlyList<ConfigOverrideDto> Overrides,  // ConfigChanged events
    Profile EffectiveProfile);     // base + overrides applied
