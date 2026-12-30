using System.Text.Json;
using Spondere.Abstractions.Events;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Policy;
using Spondere.Abstractions.Tools;
using Spondere.Client.Configuration;
using Spondere.Client.Events;
using Spondere.Client.Registries;
using Spondere.Client.Services.Config;
using Spondere.Client.Services.Tape;
using Spondere.Core.Content;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Persistence;
using Spondere.Core.Policy;

namespace Spondere.Client.Policy;

/// <summary>Gathers every policy section the gate consumes from the layer that holds it.</summary>
/// <remarks>
/// Reads filesystem rules through the path policy store, tool rules through the tool policy store and the
/// stream tape, dispatch grants through the dispatch policy store, budget values through the config service,
/// and zone paths from the client data layout.
/// Merges nothing across sections: each section keeps its layer identity. Writes nothing: the policy stores
/// and the tape remain the only write paths.
/// <para>
/// Every call gathers fresh through the underlying services. The provider owns no cache, so an edit takes
/// effect on the next evaluation.
/// </para>
/// <para>
/// An empty section is policy: no authored requirement means no hold, and no tool rule means the tool is
/// not assigned. The HITL and approval sections stay empty until the layers that hold their rows have a
/// reader.
/// </para>
/// <para>
/// The provider also gathers the two tool policy views the browser reads: the instance tool policy view
/// (registry descriptors joined with the saved rules) and the stream effective tool policy view (instance
/// base, stream overrides, effective).
/// </para>
/// </remarks>
internal sealed class PolicyProvider : IPolicyProvider
{
    private readonly IPolicyStore<PathRule> _pathPolicyStore;
    private readonly IPolicyStore<ToolRule> _toolPolicyStore;
    private readonly IPolicyStore<DispatchRule> _dispatchPolicyStore;
    private readonly ConfigService _configService;
    private readonly ClientDataLayout _dataLayout;
    private readonly IEventStreamStore _eventStreamStore;
    private readonly EventBusRegistry _busRegistry;
    private readonly ToolRegistry _toolRegistry;
    private readonly NodeProvidedToolPolicy _nodeProvidedTools;
    private readonly ILogger<PolicyProvider> _logger;

    /// <summary>Creates the provider over the services that own each section.</summary>
    /// <param name="pathPolicyStore">The policy store that owns filesystem rules.</param>
    /// <param name="toolPolicyStore">The policy store that owns instance tool rules.</param>
    /// <param name="dispatchPolicyStore">The policy store that owns instance dispatch grants.</param>
    /// <param name="configService">The config service that resolves a stream's profile and instance.</param>
    /// <param name="dataLayout">The client data layout that owns the zone paths.</param>
    /// <param name="eventStreamStore">The event stream store that holds the stream tapes.</param>
    /// <param name="busRegistry">The event bus registry for appending events to a stream's tape.</param>
    /// <param name="toolRegistry">Tool Registry</param>
    /// <param name="nodeProvidedTools">Reads the tools the instance's archetype graph declares as provided.</param>
    /// <param name="logger">Logs a tape line that does not deserialize, so a torn read is visible instead of silent.</param>
    internal PolicyProvider(
        IPolicyStore<PathRule> pathPolicyStore,
        IPolicyStore<ToolRule> toolPolicyStore,
        IPolicyStore<DispatchRule> dispatchPolicyStore,
        ConfigService configService,
        ClientDataLayout dataLayout,
        IEventStreamStore eventStreamStore,
        EventBusRegistry busRegistry,
        ToolRegistry toolRegistry,
        NodeProvidedToolPolicy nodeProvidedTools,
        ILogger<PolicyProvider> logger)
    {
        _pathPolicyStore = pathPolicyStore;
        _toolPolicyStore = toolPolicyStore;
        _dispatchPolicyStore = dispatchPolicyStore;
        _configService = configService;
        _dataLayout = dataLayout;
        _eventStreamStore = eventStreamStore;
        _busRegistry = busRegistry;
        _toolRegistry = toolRegistry;
        _nodeProvidedTools = nodeProvidedTools;
        _logger = logger;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The stream or its instance does not resolve, or the stream's budget value is malformed.</exception>
    public async Task<PolicyBundle> GetPolicyAsync(
        Guid userId,
        string projectId,
        string streamId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<PathRule> fsRules = await _pathPolicyStore
            .ReadAsync(projectId, cancellationToken);

        BudgetPolicy budget = await _configService.ResolveStreamBudgetAsync(streamId, cancellationToken);
        PolicyZones zones = new(_dataLayout.SecretsRoot, _dataLayout.SafetyConfigRoot, _dataLayout.PolicyRoot);
        IReadOnlyList<HitlRule> hitlRules = await GatherHitlRulesAsync();
        IReadOnlyList<ApprovalRecord> approvals = await GatherApprovalsAsync();
        Instance instance = await _configService.GetStreamInstanceAsync(streamId, cancellationToken);
        StreamEffectiveToolsPolicy streamToolsPolicy = await GatherStreamEffectiveToolsPolicyAsync(instance, streamId, cancellationToken);
        IReadOnlyList<DispatchRule> dispatch = await _dispatchPolicyStore.ReadAsync(instance.Id, cancellationToken);
        IReadOnlyList<string> serverDenyPatterns = []; // the server holds no deny patterns in alpha

        return new PolicyBundle(
            fsRules, budget, serverDenyPatterns, zones, hitlRules, approvals, streamToolsPolicy.Effective, dispatch);
    }

    /// <summary>Gathers the tool restrictions for the stream's instance, narrowed by the stream's tape.</summary>
    /// <remarks>
    /// Reads the instance tool rules from the tool policy store, merged with the tools the instance's archetype
    /// graph declares as provided. A locked provided tool takes its declared default rule and ignores any stored rule.
    /// An overridable provided tool takes the stored rule when one exists, and its declared default otherwise.
    /// Tools this client cannot run are dropped from the effective set.
    /// Allow means the tool is assigned. Deny means it is not assigned to the instance. Hitl means it is assigned but needs supervision.
    /// The stream's tool policy override events are read from the tape in order and applied on top. A stream
    /// can only narrow (Deny or Hitl) or remove its own narrowing (null restriction reverts to the instance base).
    /// A stream cannot widen what the instance denied. A stream override never applies to a locked provided tool.
    /// <see cref="StreamEffectiveToolsPolicy.UserOverridable"/> is false for a locked provided tool.
    /// </remarks>
    /// <param name="streamId">The stream whose instance holds the tool rules.</param>
    /// <param name="cancellationToken">Cancels the gather.</param>
    /// <exception cref="InvalidOperationException">The stream was not found, the stream has no instance reference, or the instance was not found.</exception>
    /// <returns>The stream's tool policy view: the registry descriptors, the instance base rules, the stream overrides, the effective policy, and per-tool editability. Never null.</returns>
    public async Task<StreamEffectiveToolsPolicy> GatherStreamEffectiveToolsPolicyAsync(
        string streamId,
        CancellationToken cancellationToken)
        => await GatherStreamEffectiveToolsPolicyAsync(
            await _configService.GetStreamInstanceAsync(streamId, cancellationToken),
            streamId,
            cancellationToken);

    /// <summary>Gathers the tool restrictions for a resolved instance, narrowed by the stream's tape.</summary>
    /// <param name="instance">The instance whose tool rules are the base.</param>
    /// <param name="streamId">Id of the stream whose tape carries the overrides.</param>
    /// <param name="cancellationToken">Cancels the gather.</param>
    /// <returns>The stream's tool policy view. Never null.</returns>
    private async Task<StreamEffectiveToolsPolicy> GatherStreamEffectiveToolsPolicyAsync(
        Instance instance,
        string streamId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<NodeProvidedToolDeclaration> provided =
            await _nodeProvidedTools.GetProvidedToolsForInstanceAsync(instance.Id, cancellationToken);
        Dictionary<string, PolicyRuleType> instanceBase = await GetInstanceToolAccess(instance, provided, cancellationToken);
        Dictionary<string, PolicyRuleType?> streamOverrides = await ReadToolPolicyOverridesAsync(streamId, cancellationToken);
        HashSet<string> lockedProvided = LockedProvidedToolNames(provided);
        Dictionary<string, PolicyRuleType> availableBase = instanceBase
            .Where(kvp => IsToolAvailable(kvp.Key))
            .ToDictionary(kvp => kvp.Key, kvp => kvp.Value, StringComparer.Ordinal);

        Dictionary<string, PolicyRuleType> effectiveToolPolicies = new(StringComparer.Ordinal);

        foreach ((string toolName, PolicyRuleType baseAccess) in availableBase)
        {
            // Tools denied at the instance level are not added to the stream effective tools list so the LLM cannot see them at all
            if (baseAccess == PolicyRuleType.Deny) continue;

            PolicyRuleType effective = baseAccess;

            if (!lockedProvided.Contains(toolName)
                && streamOverrides.TryGetValue(toolName, out PolicyRuleType? streamRestriction)
                && streamRestriction is not null)
                effective = Strictest(baseAccess, streamRestriction.Value);

            effectiveToolPolicies[toolName] = effective;
        }

        IReadOnlyList<ToolDescriptor> descriptors = _toolRegistry.GetAllDescriptors();
        Dictionary<string, bool> userOverridable = descriptors.ToDictionary(
            d => d.ToolName,
            d => !lockedProvided.Contains(d.ToolName),
            StringComparer.Ordinal);

        return new StreamEffectiveToolsPolicy(descriptors, availableBase, streamOverrides, effectiveToolPolicies, userOverridable);
    }

    /// <summary>Gathers the instance tool policy view: every stored, provided, or registered tool with its effective rule.</summary>
    /// <remarks>
    /// A tool with no saved rule carries Deny, except for a tool the instance's archetype graph declares as provided:
    /// a locked provided tool carries its declared default rule and ignores any saved rule, an overridable provided
    /// tool carries the saved rule when one exists and its declared default otherwise. A saved rule for a tool this
    /// client cannot run is kept in the output, so the surface can report it as unavailable.
    /// </remarks>
    /// <param name="instanceId">The instance whose tool rules are read.</param>
    /// <param name="cancellationToken">Cancels the gather.</param>
    /// <exception cref="InvalidOperationException">The instance does not exist.</exception>
    /// <returns>The merged rules (registered tools in registry order, then any unregistered stored or provided tools in name order) and the registry descriptors. Never null.</returns>
    public async Task<(IReadOnlyList<ToolRule> Rules, IReadOnlyList<ToolDescriptor> Descriptors)> GatherInstanceToolsPolicyAsync(string instanceId, CancellationToken cancellationToken)
    {
        IReadOnlyList<ToolDescriptor> toolDescriptors = _toolRegistry.GetAllDescriptors();
        IReadOnlyList<NodeProvidedToolDeclaration> provided =
            await _nodeProvidedTools.GetProvidedToolsForInstanceAsync(instanceId, cancellationToken);
        Dictionary<string, NodeProvidedToolDeclaration> providedByTool = provided.ToDictionary(p => p.ToolName, StringComparer.Ordinal);
        IReadOnlyList<ToolRule> currentPolicy = await _toolPolicyStore.ReadAsync(instanceId, cancellationToken);

        Dictionary<string, ToolRule> currentByTool = currentPolicy
            .ToDictionary(r => r.ToolName, StringComparer.Ordinal);

        List<ToolRule> mergedRules = toolDescriptors
            .Select(d => ResolveRule(d.ToolName, currentByTool, providedByTool))
            .ToList();

        HashSet<string> covered = mergedRules.Select(r => r.ToolName).ToHashSet(StringComparer.Ordinal);
        IEnumerable<string> uncovered = currentByTool.Keys
            .Union(providedByTool.Keys, StringComparer.Ordinal)
            .Where(name => !covered.Contains(name))
            .OrderBy(name => name, StringComparer.Ordinal);

        foreach (string toolName in uncovered)
            mergedRules.Add(ResolveRule(toolName, currentByTool, providedByTool));

        return (mergedRules, toolDescriptors);
    }

    /// <summary>Gathers the HITL requirements that apply to the project.</summary>
    /// <returns>The requirements. Empty until the requirement rows have a producer. Never null.</returns>
    private static Task<IReadOnlyList<HitlRule>> GatherHitlRulesAsync()
    {
        // placeholder: HITL requirement rows, read from the project entity data
        return Task.FromResult<IReadOnlyList<HitlRule>>([]);
    }

    /// <summary>Gathers the approvals that are valid for the stream.</summary>
    /// <returns>The approvals. Empty until the approval store has a producer. Never null.</returns>
    private static Task<IReadOnlyList<ApprovalRecord>> GatherApprovalsAsync()
    {
        // placeholder: stream approvals, read from the server's approval store
        return Task.FromResult<IReadOnlyList<ApprovalRecord>>([]);
    }

    /// <summary>Reads a stream's recorded tool policy overrides from the tape, indexed by tool name.</summary>
    /// <remarks>
    /// Reads every tool policy changed event from the tape in tape order. Last event per tool wins. A line
    /// that is not a tool policy change, or that carries no tool name, is skipped.
    /// </remarks>
    /// <param name="streamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The overrides keyed by tool name. Empty when none were recorded. Never null.</returns>
    private async Task<Dictionary<string, PolicyRuleType?>> ReadToolPolicyOverridesAsync(
        string streamId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = await _eventStreamStore.ReadAllAsync(streamId, cancellationToken);

        Dictionary<string, PolicyRuleType?> overrides = new(StringComparer.Ordinal);

        foreach (string line in lines)
        {
            EventEnvelope? envelope = TapeLineReader.Read(line, streamId, _logger);

            if (envelope is null || envelope.Type != StructuralEventTypes.ToolPolicyChanged)
                continue;

            JsonElement data = envelope.Data as JsonElement? ?? throw new InvalidOperationException("Tool policy event has no data, which means the Event Stream is malformed and might have been tampered with.");

            ToolPolicyOverrideData? overrideData = data.Deserialize<ToolPolicyOverrideData>(SpondereJson.Options);
            if (overrideData is null)
                continue;

            overrides[overrideData.ToolName] = overrideData.Restriction;
        }

        return overrides;
    }

    /// <summary>The payload of a tool policy changed event on the stream tape.</summary>
    /// <param name="ToolName">The tool the override applies to.</param>
    /// <param name="Restriction">The restriction to apply, or null to remove the stream's narrowing for the tool.</param>
    private sealed record ToolPolicyOverrideData(string ToolName, PolicyRuleType? Restriction);

    /// <summary>Reads an instance's effective instance-level access map, merged with the archetype's provided tools.</summary>
    /// <remarks>
    /// Stored rules for ordinary tools are carried through unchanged. A locked provided tool takes its declared
    /// default rule and ignores any stored rule; an overridable provided tool takes the stored rule when one exists
    /// and its declared default otherwise. Provided tools with no stored rule are added to the map.
    /// </remarks>
    /// <param name="instance">The instance whose tool rules are read.</param>
    /// <param name="provided">The provided tools the instance's archetype graph declares.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>One entry per assigned tool. Empty when the instance holds no rule and the graph provides none. Never null.</returns>
    private async Task<Dictionary<string, PolicyRuleType>> GetInstanceToolAccess(
        Instance instance,
        IReadOnlyList<NodeProvidedToolDeclaration> provided,
        CancellationToken cancellationToken)
    {
        Dictionary<string, PolicyRuleType> access = (await _toolPolicyStore.ReadAsync(instance.Id, cancellationToken))
            .ToDictionary(r => r.ToolName, r => r.PolicyRule, StringComparer.Ordinal);

        foreach (NodeProvidedToolDeclaration declaration in provided)
            access[declaration.ToolName] = ResolveProvidedRule(declaration, access.GetValueOrDefault(declaration.ToolName));

        return access;
    }

    /// <summary>Resolves the effective rule for a provided tool against the stored rule, if any.</summary>
    private static PolicyRuleType ResolveProvidedRule(NodeProvidedToolDeclaration declaration, PolicyRuleType? stored) =>
        declaration.UserOverridable
            ? stored ?? declaration.DefaultRule
            : declaration.DefaultRule;

    /// <summary>Resolves the rule a tool carries in the instance tool policy view.</summary>
    private static ToolRule ResolveRule(
        string toolName,
        Dictionary<string, ToolRule> storedByTool,
        Dictionary<string, NodeProvidedToolDeclaration> providedByTool)
    {
        storedByTool.TryGetValue(toolName, out ToolRule? stored);
        return providedByTool.TryGetValue(toolName, out NodeProvidedToolDeclaration? declaration)
            ? new ToolRule(toolName, ResolveProvidedRule(declaration, stored?.PolicyRule))
            : stored ?? new ToolRule(toolName, PolicyRuleType.Deny);
    }

    /// <summary>Reports whether this client can run the tool at all.</summary>
    /// <remarks>Availability is the registry: built-in tools and the MCP tools of the servers configured and connected on this client.</remarks>
    private bool IsToolAvailable(string toolName) => _toolRegistry.GetDescriptor(toolName) is not null;

    /// <summary>Collects the names of the provided tools the user may not override.</summary>
    private static HashSet<string> LockedProvidedToolNames(IReadOnlyList<NodeProvidedToolDeclaration> provided) =>
        provided.Where(p => !p.UserOverridable).Select(p => p.ToolName).ToHashSet(StringComparer.Ordinal);

    private static PolicyRuleType Strictest(PolicyRuleType a, PolicyRuleType b) => (PolicyRuleType)Math.Max((int)a, (int)b);

    /// <summary>Records a tool policy override on the stream's tape.</summary>
    /// <remarks>
    /// The override narrows the instance's tool policy at the stream scope. A null restriction removes the
    /// stream's narrowing for the tool, reverting it to the instance base. The write goes through the stream's
    /// bus, which persists it to the tape.
    /// </remarks>
    /// <param name="streamId">Id of the stream.</param>
    /// <param name="toolName">The tool the override applies to.</param>
    /// <param name="restriction">The restriction to apply, or null to remove the stream's narrowing for the tool.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task RecordToolPolicyOverrideAsync(
        string streamId,
        string toolName,
        PolicyRuleType? restriction,
        CancellationToken cancellationToken)
    {
        EventEnvelope envelope = new(
            StructuralEventTypes.ToolPolicyChanged,
            EventEnvelope.CurrentSchemaVersion,
            DateTimeOffset.UtcNow,
            runId: null,
            parentRunId: null,
            nodeId: null,
            nodeType: null,
            loopContext: null,
            seq: null,
            data: new Dictionary<string, object?>
            {
                [EventDataFields.ToolName] = toolName,
                [EventDataFields.Restriction] = restriction?.ToString()
            },
            contentInfos: null);

        await _busRegistry.GetOrCreate(streamId).AppendAsync(envelope, cancellationToken);
    }
}
