using Spondere.Abstractions.Tools;

namespace Spondere.Abstractions.Capabilities.Interfaces;

/// <summary>Provides the list of tools the model may call.</summary>
/// <remarks>
/// This interface marks a capability contract. A node declares it on its descriptor and resolves it through INodeContext.GetCapability<T>().
/// </remarks>
public interface IToolListProvider : INodeCapability
{
    /// <summary>Retrieves the list of available tool descriptors.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The tool descriptors the model may call, or null when the capability is not granted. An empty list means no tools are assigned to the instance.</returns>
    Task<IReadOnlyList<ToolDescriptor>?> GetToolListAsync(CancellationToken cancellationToken);
}
