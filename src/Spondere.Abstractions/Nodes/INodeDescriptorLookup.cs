using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

// Read-only lookup for node descriptor and defaults by type name.
// ConfigSurfaceExtractor needs this to walk a graph's input ports and
// read node default values. Engine's NodeRegistry implements this;
// Config consumes the abstraction. Lookups return cached data, never
// touch the node instance.
public interface INodeDescriptorLookup
{
    NodeDescriptor? ResolveDescriptor(string nodeType);

    NodeDefaults? ResolveDefaults(string nodeType);
}