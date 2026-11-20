using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Tools;
using Spondere.Client.Policy;
using Spondere.Client.Registries;
using Spondere.Core.Content;

namespace Spondere.Client.Capabilities;

/// <summary>Provides the tool list for the current stream.</summary>
internal sealed class ToolListProvider : IToolListProvider
{
    private readonly IPolicyProvider _policyProvider;
    private readonly ToolRegistry _toolRegistry;
    private readonly string _streamId;

    internal ToolListProvider(
        string streamId,
        IPolicyProvider policyProvider,
        ToolRegistry toolRegistry)
    {
        _policyProvider = policyProvider;
        _toolRegistry = toolRegistry;
        _streamId = streamId;
    }

    public async Task<IReadOnlyList<ToolDescriptor>?> GetToolListAsync(CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, PolicyRuleType> toolsNames = await _policyProvider.GatherStreamEffectiveToolsPolicyAsync(_streamId, cancellationToken);
        return _toolRegistry.GetDescriptors(toolsNames.Keys.ToList());
    }
}