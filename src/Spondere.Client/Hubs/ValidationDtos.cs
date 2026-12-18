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
    string Resolution)
{
    /// <summary>Maps a validation issue onto its wire type.</summary>
    internal static ValidationIssueDto From(Spondere.Client.Engine.Validation.ValidationIssue issue) =>
        new(issue.Check, issue.Key, issue.Problem, issue.Resolution);
}

/// <summary>The outcome of validating a graph on the wire.</summary>
/// <param name="Passed">Whether the graph passed.</param>
/// <param name="Hash">The graph's validation hash; empty when validation failed.</param>
/// <param name="Issues">The issues found; empty on a pass.</param>
/// <param name="BackEdges">The keys of the edges that close a loop; empty when the graph has none, or when validation failed.</param>
public sealed record ValidationResultDto(
    bool Passed,
    string Hash,
    IReadOnlyList<ValidationIssueDto> Issues,
    IReadOnlyList<string> BackEdges);

/// <summary>A crash draft's payload on the wire.</summary>
/// <remarks>Carries the editing document and the hash of its last valid state. Notes are optional so drafts written before they existed still load.</remarks>
public sealed record DraftPayloadDto(
    string ArchetypeId,
    string Name,
    ArchetypeGraph Graph,
    ConfigPageLayout Layout,
    string? LastValidatedHash,
    IReadOnlyList<string>? Projections,
    ControlTriggerBindings? ControlTriggerBindings,
    string? EntryNodeId,
    IReadOnlyList<ArchetypeNote>? Notes = null);

/// <summary>One crash draft's recovery list row on the wire.</summary>
public sealed record DraftEntryDto(
    string ArchetypeId,
    string Name,
    DateTime SavedAt);
