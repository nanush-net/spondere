namespace Spondere.Abstractions.Capabilities.Interfaces;

/// <summary>Controls the run a node belongs to.</summary>
/// <remarks>
/// Declared as a capability on a node's descriptor and granted per run.
/// </remarks>
public interface IRunControl : INodeCapability
{
    /// <summary>Stops the run.</summary>
    /// <remarks>The run finishes its in-flight node work and records the stop as an aborted run.</remarks>
    /// <param name="reason">Reason recorded on the run's abort event, or null when no reason is given.</param>
    void Stop(string? reason);
}
