namespace Spondere.Abstractions.Capabilities.Interfaces;

// Capability for run control. Future run verbs (pause, resume, status) extend
// this interface.
public interface IRunControl : ICapability
{
    void Stop(string? reason);
}