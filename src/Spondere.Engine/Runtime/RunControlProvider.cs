using Spondere.Abstractions.Capabilities.Interfaces;

namespace Spondere.Engine.Runtime;

// Engine-side provider of the run-control capability.
// Run-scoped: one instance per run, created by the registered factory at run start.
internal sealed class RunControlProvider : IRunControl
{
    private readonly GraphRunState _run;

    public RunControlProvider(GraphRunState run)
    {
        _run = run;
    }

    // Routes into the single abort funnel shared with user STOP.
    public void Stop(string? reason) => _run.RequestStop(reason);
}