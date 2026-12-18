using Spondere.Client.Config;
using Spondere.Client.Engine.Validation;
using Spondere.Client.Projections;
using Spondere.Client.Registries;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;

namespace Spondere.Client.Services.Entities;

/// <summary>Imports an archetype file from the storage format into a new archetype.</summary>
/// <remarks>
/// The file is parsed, the graph is validated with the same validator the editor uses, and the archetype is
/// created through <see cref="EntityService"/>. A file that fails validation is imported anyway, carrying an
/// empty validation hash, so the issues can be fixed in the editor; a file that does not parse is rejected
/// with nothing created.
/// </remarks>
public sealed class ArchetypeImportService
{
    private readonly EntityService _entityService;
    private readonly NodeRegistry _nodeRegistry;
    private readonly GraphTypeRegistry _graphTypeRegistry;
    private readonly ProjectionDefinitionRegistry _projectionDefinitionRegistry;

    internal ArchetypeImportService(
        EntityService entityService,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        ProjectionDefinitionRegistry projectionDefinitionRegistry)
    {
        _entityService = entityService;
        _nodeRegistry = nodeRegistry;
        _graphTypeRegistry = graphTypeRegistry;
        _projectionDefinitionRegistry = projectionDefinitionRegistry;
    }

    /// <summary>Imports an archetype from a storage-format JSON document.</summary>
    /// <param name="json">The file's contents.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>What the import did, with the created archetype's identity, or the rejection reason.</returns>
    internal async Task<ArchetypeImportResult> ImportAsync(string json, CancellationToken cancellationToken)
    {
        (Archetype? parsed, string? error) = EntityService.StorageJson.TryRead<Archetype>(json, "The file");
        if (parsed is null)
            return ArchetypeImportResult.Rejected(error!);

        // Deserialization can leave members null even though the types are non-nullable, so a hand-written
        // file with missing pieces is rejected rather than stored.
        if (parsed.Graph is null || parsed.Layout is null
            || parsed.Graph.Nodes is null || parsed.Graph.Edges is null
            || parsed.Graph.Nodes.Any(node => node is null)
            || parsed.Graph.Edges.Any(edge => edge is null))
            return ArchetypeImportResult.Rejected("The file is missing the graph or the layout.");

        ValidationResult result = GraphValidator.Validate(
            parsed.Graph.Nodes,
            parsed.Graph.Edges,
            _nodeRegistry,
            _graphTypeRegistry,
            parsed.Graph.Variables,
            parsed.Projections,
            parsed.ControlTriggerBindings,
            _projectionDefinitionRegistry.GetControlsByProjectionId(),
            parsed.EntryNodeId);

        bool passed = result.Graph is not null;
        ArchetypeGraph graph = passed ? result.Graph!.ArchetypeGraph : parsed.Graph;

        Archetype created = await _entityService.CreateArchetypeAsync(
            parsed.Name ?? "Imported",
            graph,
            parsed.Layout,
            cancellationToken,
            parsed.Projections,
            parsed.ControlTriggerBindings,
            parsed.EntryNodeId,
            parsed.Notes,
            validationHash: passed ? result.Graph!.GraphHash : string.Empty);

        return passed
            ? ArchetypeImportResult.Imported(created.Id, created.Name)
            : ArchetypeImportResult.ImportedWithIssues(created.Id, created.Name, result.Report!.Issues);
    }
}
