using Spondere.Abstractions;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;

namespace Spondere.Client.Hubs;

/// <summary>A pool's identity and metadata on the wire.</summary>
public sealed record PoolDescriptorDto(
    string Id,
    string Name,
    string TypeName,
    ComponentScope ComponentScope);

/// <summary>One pool entry on the wire.</summary>
public sealed record PoolEntryDto(
    string Id,
    IReadOnlyDictionary<string, string>? Properties);

/// <summary>One editable property of a pool entry, on the wire.</summary>
/// <remarks>The UI renders a labelled input per field, so a user never enters a raw property key.</remarks>
public sealed record PoolEntryFieldDto(
    string Key,
    string Label,
    string? Tooltip,
    string? Placeholder,
    bool Required,
    string? Widget,
    string? TargetTypeName);

/// <summary>A graph type that can hold pools, on the wire.</summary>
/// <remarks>The pool creation flow picks from these, so a type that gains pool support needs no UI change.</remarks>
public sealed record PoolTypeSummaryDto(
    string TypeName,
    string DisplayName,
    string EntryIdPlaceholder,
    IReadOnlyList<PoolEntryFieldDto> Fields);