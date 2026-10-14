namespace Spondere.Abstractions.Capabilities;

// Marker interface for all capability contracts. Constrains Capability.Use<T>
// and CapabilityRegistry.Register*<T> to actual capability interfaces.
public interface ICapability;