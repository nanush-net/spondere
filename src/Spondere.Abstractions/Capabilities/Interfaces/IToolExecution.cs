using Spondere.Abstractions.Capabilities.ToolCalls;
using Spondere.Abstractions.Events;

namespace Spondere.Abstractions.Capabilities.Interfaces;

public interface IToolExecution : INodeCapability
{
    Task<ToolCallGateResult> RequestToolCallAsync(ToolCallGateRequest request, IEventEmitter eventEmitter, CancellationToken cancellationToken);
}
