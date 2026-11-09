using Spondere.Abstractions.Capabilities.Interfaces;

namespace Spondere.Client.Engine.Runtime;

/// <summary>Stops the run a node belongs to.</summary>
/// <remarks>Run-scoped: the engine builds one instance per run from the registered factory at run start.</remarks>
internal sealed class RunControlProvider : IRunControl
{
    private readonly GraphRunState _run;

    public RunControlProvider(GraphRunState run)
    {
        _run = run;
    }

    /// <summary>Stops the run.</summary>
    /// <remarks>Routes into the same abort path a user stop takes.</remarks>
    /// <param name="reason">Reason for the stop, or null.</param>
    public void Stop(string? reason) => _run.RequestStop(reason);
}
