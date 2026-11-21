namespace Spondere.Abstractions.Capabilities;

/// <summary>Marks an interface as a capability contract.</summary>
/// <remarks>
/// A node declares a capability by type on its descriptor and resolves it through
/// <see cref="Nodes.INodeContext.GetCapability{T}"/>. The marker constrains capability declarations to
/// real capability interfaces.
/// </remarks>
public interface ICapability;

public interface INodeCapability : ICapability;
public interface IToolCapability : ICapability;
