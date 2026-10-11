using Spondere.Core.Config;
using Spondere.Core.Graphs;

namespace Spondere.Client.Hubs;

// Wire DTOs for graph validation. Positional records, matching HubDtos.cs -
// these cross the SignalR boundary and serialize with the hub's camelCase
// protocol (not SpondereJson's snake_case storage format). The engine's
// ValidationIssue/ValidationReport stay internal; the hub maps them here.
public sealed record ValidationIssueDto(
    string Check,
    string? Key,
    string Problem,
    string Resolution);

public sealed record ValidationResultDto(
    bool Passed,
    string Hash,
    IReadOnlyList<ValidationIssueDto> Issues);

// Crash draft wire types (D-UI-024). The payload carries the editing document
// plus the last-validated hash; the entry is the recovery list row.
public sealed record DraftPayloadDto(
    string ArchetypeId,
    string Name,
    ArchetypeGraph Graph,
    ConfigPageLayout Layout,
    string? LastValidatedHash);

public sealed record DraftEntryDto(
    string ArchetypeId,
    string Name,
    DateTime SavedAt);
