using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Tools;
using Spondere.Client.Policy;
using Spondere.Client.Registries;

namespace Spondere.Client.Capabilities;

/// <summary>Provides the tool list for the current stream.</summary>
internal sealed class ToolListProvider : IToolListProvider
{
    private readonly IPolicyProvider _policyProvider;
    private readonly ToolRegistry _toolRegistry;
    private readonly string _streamId;
    private readonly IReadOnlyList<ProvidedToolDeclaration> _providedTools;

    internal ToolListProvider(
        string streamId,
        IPolicyProvider policyProvider,
        ToolRegistry toolRegistry,
        IReadOnlyList<ProvidedToolDeclaration>? providedTools = null)
    {
        _policyProvider = policyProvider;
        _toolRegistry = toolRegistry;
        _streamId = streamId;
        _providedTools = providedTools ?? [];
    }

    public async Task<IReadOnlyList<ToolDescriptor>?> GetToolListAsync(CancellationToken cancellationToken)
    {
        StreamEffectiveToolsPolicy policy = await _policyProvider.GatherStreamEffectiveToolsPolicyAsync(_streamId, cancellationToken);

        List<string> toolNames = policy.Effective.Keys.ToList();
        foreach (ProvidedToolDeclaration provided in _providedTools)
        {
            if (!toolNames.Contains(provided.ToolName))
                toolNames.Add(provided.ToolName);
        }

        return _toolRegistry.GetDescriptors(toolNames);
    }
}
