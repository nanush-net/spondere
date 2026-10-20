using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;

namespace Spondere.Client.Hubs;

/// <summary>One graph validation issue on the wire.</summary>
/// <remarks>
/// Crosses the SignalR boundary and serializes with the hub protocol, not the shared storage options. The
/// engine's validation types stay internal; the hub maps them here.
/// </remarks>
public sealed record ValidationIssueDto(
    string Check,
    string? Key,
    string Problem,
    string Resolution);

/// <summary>The outcome of validating a graph on the wire.</summary>
public sealed record ValidationResultDto(
    bool Passed,
    string Hash,
    IReadOnlyList<ValidationIssueDto> Issues);

/// <summary>A crash draft's payload on the wire.</summary>
/// <remarks>Carries the editing document and the hash of its last valid state.</remarks>
public sealed record DraftPayloadDto(
    string ArchetypeId,
    string Name,
    ArchetypeGraph Graph,
    ConfigPageLayout Layout,
    string? LastValidatedHash,
    IReadOnlyList<string>? Projections,
    ControlTriggerBindings? ControlTriggerBindings);

/// <summary>One crash draft's recovery list row on the wire.</summary>
public sealed record DraftEntryDto(
    string ArchetypeId,
    string Name,
    DateTime SavedAt);
