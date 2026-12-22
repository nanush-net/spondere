using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Tools;
using Spondere.Client.Policy;
using Spondere.Client.Registries;

namespace Spondere.Client.Capabilities;

/// <summary>Provides the tool list for the current stream.</summary>
/// <remarks>
/// The list is the stream's effective tool policy: the instance's rules narrowed by the stream's overrides.
/// A tool the graph provides appears under its declared or stored rule; a tool the policy denies does not appear.
/// </remarks>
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
        StreamEffectiveToolsPolicy policy = await _policyProvider.GatherStreamEffectiveToolsPolicyAsync(_streamId, cancellationToken);
        return _toolRegistry.GetDescriptors(policy.Effective.Keys.ToList());
    }
}
