using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

/// <summary>Reads a node's descriptor and defaults by node type name.</summary>
/// <remarks>
/// Config resolution walks a graph's input ports and reads node default values, which needs descriptor and
/// defaults lookup without instantiating the node. Lookups return cached data and never touch the node
/// instance.
/// </remarks>
public interface INodeDescriptorLookup
{
    /// <summary>Resolves a node type's descriptor.</summary>
    /// <param name="nodeType">Node type name.</param>
    /// <returns>The descriptor, or null when the type is not registered.</returns>
    NodeDescriptor? ResolveDescriptor(string nodeType);

    /// <summary>Resolves a node type's declared defaults.</summary>
    /// <param name="nodeType">Node type name.</param>
    /// <returns>The defaults, or null when the type declares none or is not registered.</returns>
    NodeDefaults? ResolveDefaults(string nodeType);
}
