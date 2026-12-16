using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Projections;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Engine.Validation;
using Spondere.Client.Projections;
using Spondere.Client.Services;
using Spondere.Client.Services.Config;
using Spondere.Client.Services.Editor;
using Spondere.Client.Config;
using Spondere.Client.Registries;
using Spondere.Core.Entities;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for the archetype editor: validation, drafts, layout, and the registries it renders from.</summary>
[Authorize]
public sealed class EditorHub : Hub
{
    private readonly CrashDraftService _crashDraftService;
    private readonly EditorLayoutService _editorLayoutService;
    private readonly NodeRegistry _nodeRegistry;
    private readonly GraphTypeRegistry _graphTypeRegistry;
    private readonly ProjectionDefinitionRegistry _projectionDefinitionRegistry;
    private readonly ILogger<EditorHub> _logger;

    public EditorHub(
        CrashDraftService crashDraftService,
        EditorLayoutService editorLayoutService,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        ProjectionDefinitionRegistry projectionDefinitionRegistry,
        ILogger<EditorHub> logger)
    {
        _crashDraftService = crashDraftService;
        _editorLayoutService = editorLayoutService;
        _nodeRegistry = nodeRegistry;
        _graphTypeRegistry = graphTypeRegistry;
        _projectionDefinitionRegistry = projectionDefinitionRegistry;
        _logger = logger;
    }

    /// <summary>Validates an archetype in full.</summary>
    public Task<ValidationResultDto> ValidateGraph(Archetype archetype)
    {
        ValidationResult result = GraphValidator.Validate(
            archetype.Graph.Nodes,
            archetype.Graph.Edges,
            _nodeRegistry,
            _graphTypeRegistry,
            archetype.Graph.Variables,
            archetype.Projections,
            archetype.ControlTriggerBindings,
            _projectionDefinitionRegistry.GetControlsByProjectionId(),
            archetype.EntryNodeId);

        if (result.Graph is not null)
            return Task.FromResult(new ValidationResultDto(true, result.Graph.GraphHash, [], result.Graph.BackEdgeKeys));

        IReadOnlyList<ValidationIssueDto> issues = result.Report!.Issues
            .Select(ToValidationIssueDto)
            .ToList();
        return Task.FromResult(new ValidationResultDto(false, string.Empty, issues, []));
    }

    /// <summary>Runs one validation check against an archetype.</summary>
    /// <remarks>Every issue the check found is returned. An empty list means the check passed; null is never returned.</remarks>
    public Task<IReadOnlyList<ValidationIssueDto>> RunCheck(string checkName, Archetype archetype)
    {
        IReadOnlyList<ValidationIssue> issues = GraphValidator.RunCheck(
            checkName,
            archetype.Graph.Nodes,
            archetype.Graph.Edges,
            _nodeRegistry,
            _graphTypeRegistry,
            archetype.Graph.Variables,
            archetype.Projections,
            archetype.ControlTriggerBindings,
            _projectionDefinitionRegistry.GetControlsByProjectionId(),
            archetype.EntryNodeId);

        IReadOnlyList<ValidationIssueDto> dtos = issues.Select(ToValidationIssueDto).ToList();
        return Task.FromResult(dtos);
    }

    private static ValidationIssueDto ToValidationIssueDto(ValidationIssue issue) =>
        new(issue.Check, issue.Key, issue.Problem, issue.Resolution);

    /// <summary>Saves a crash draft for an archetype.</summary>
    public Task SaveCrashDraft(DraftPayloadDto draft)
        => _crashDraftService.SaveDraftAsync(
            new CrashDraft(
                draft.ArchetypeId,
                draft.Name,
                draft.Graph,
                draft.Layout,
                draft.LastValidatedHash,
                draft.Projections,
                draft.ControlTriggerBindings,
                draft.EntryNodeId,
                DateTime.UtcNow,
                draft.Notes),
            Context.ConnectionAborted);

    /// <summary>Loads an archetype's crash draft.</summary>
    public async Task<DraftPayloadDto?> LoadCrashDraft(string archetypeId)
    {
        CrashDraft? draft = await _crashDraftService.LoadDraftAsync(archetypeId, Context.ConnectionAborted);
        return draft is null
            ? null
            : new DraftPayloadDto(
                draft.ArchetypeId,
                draft.Name,
                draft.Graph,
                draft.Layout,
                draft.LastValidatedHash,
                draft.Projections,
                draft.ControlTriggerBindings,
                draft.EntryNodeId,
                draft.Notes);
    }

    /// <summary>Lists the saved crash drafts.</summary>
    public async Task<IReadOnlyList<DraftEntryDto>> ListCrashDrafts()
    {
        IReadOnlyList<CrashDraft> drafts = await _crashDraftService.ListDraftsAsync(Context.ConnectionAborted);
        return drafts
            .Select(d => new DraftEntryDto(d.ArchetypeId, d.Name, d.SavedAt))
            .ToList();
    }

    /// <summary>Deletes an archetype's crash draft.</summary>
    public Task<bool> DeleteCrashDraft(string archetypeId)
        => Task.FromResult(_crashDraftService.DeleteDraft(archetypeId));

    /// <summary>Gets this device's saved editor layout.</summary>
    public async Task<EditorLayoutDto?> GetEditorLayout()
    {
        try
        {
            EditorLayoutFile? layout = await _editorLayoutService.LoadAsync(Context.ConnectionAborted);
            return layout is null ? null : new EditorLayoutDto(layout.OuterLayout);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetEditorLayout failed");
            throw;
        }
    }

    /// <summary>Saves this device's editor layout.</summary>
    public Task SaveEditorLayout(string outerLayout)
        => _editorLayoutService.SaveAsync(
            new EditorLayoutFile(outerLayout),
            Context.ConnectionAborted);

    /// <summary>Gets every registered node type's descriptor.</summary>
    public Task<NodeDescriptorListDto> GetNodeDescriptors()
    {
        IReadOnlyList<NodeDescriptorDto> descriptors = _nodeRegistry
            .GetAllWithTypeNames()
            .Select(d => new NodeDescriptorDto(
                d.NodeType,
                d.Descriptor.Category,
                d.Descriptor.Description,
                d.Descriptor.InputPorts.Select(ToPortDto).ToList(),
                d.Descriptor.OutputPorts.Select(ToPortDto).ToList(),
                (d.Descriptor.ValueFields ?? []).Select(ToValueFieldDto).ToList(),
                ToDefaultsDto(_nodeRegistry.ResolveDefaults(d.NodeType)),
                d.Descriptor.IsTrigger,
                (d.Descriptor.EmittedEvents ?? []).Select(ToNodeEventDto).ToList()))
            .ToList();

        return Task.FromResult(new NodeDescriptorListDto(descriptors));
    }

    /// <summary>Gets every registered projection with the controls it declares.</summary>
    public Task<IReadOnlyList<ProjectionDto>> GetProjections()
    {
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>> controlsByProjectionId =
            _projectionDefinitionRegistry.GetControlsByProjectionId();
        IReadOnlyDictionary<string, string> displayNamesByProjectionId =
            _projectionDefinitionRegistry.GetDisplayNamesByProjectionId();

        List<ProjectionDto> projections = controlsByProjectionId
            .Select(entry => new ProjectionDto(
                entry.Key,
                displayNamesByProjectionId.GetValueOrDefault(entry.Key, entry.Key),
                entry.Value
                    .Select(ProjectionControlDto.From)
                    .ToList()))
            .OrderBy(projection => projection.Id, StringComparer.Ordinal)
            .ToList();

        return Task.FromResult<IReadOnlyList<ProjectionDto>>(projections);
    }

    /// <summary>Maps an event descriptor onto its wire type.</summary>
    private static NodeEventDto ToNodeEventDto(NodeEventDescriptor e) => new(e.Type, e.Description);

    /// <summary>Maps a value field descriptor onto its wire type.</summary>
    private ValueFieldDto ToValueFieldDto(ValueFieldDescriptor field)
    {
        TypeDefinitionDto? typeDefinition = null;
        if (_graphTypeRegistry.HasDefinition(field.TypeName))
            typeDefinition = ConfigHub.ToTypeDefinitionDto(_graphTypeRegistry.ResolveDefinition(field.TypeName));

        return new ValueFieldDto(
            field.Name,
            field.TypeName,
            typeDefinition,
            field.Default is null ? null : JsonSerializer.SerializeToElement(field.Default, SpondereJson.Options),
            field.Tooltip);
    }

    /// <summary>Maps a node type's declared defaults onto the wire.</summary>
    private static IReadOnlyDictionary<string, JsonElement> ToDefaultsDto(NodeDefaults? defaults) =>
        defaults is null
            ? new Dictionary<string, JsonElement>()
            : defaults.Values.ToDictionary(
                kvp => kvp.Key,
                kvp => JsonSerializer.SerializeToElement(kvp.Value, SpondereJson.Options));

    /// <summary>Maps a port descriptor onto its wire type.</summary>
    private PortDescriptorDto ToPortDto(PortDescriptor p)
    {
        TypeDefinitionDto? typeDefinition = null;
        if (_graphTypeRegistry.HasDefinition(p.TypeName))
            typeDefinition = ConfigHub.ToTypeDefinitionDto(_graphTypeRegistry.ResolveDefinition(p.TypeName));

        return new PortDescriptorDto(
            p.Name,
            p.TypeName,
            p.Direction.ToString(),
            p.Convergence.ToString(),
            p.Required,
            typeDefinition,
            p.Tooltip);
    }
}
