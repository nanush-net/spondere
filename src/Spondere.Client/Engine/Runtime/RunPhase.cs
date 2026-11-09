namespace Spondere.Client.Engine.Runtime;

/// <summary>The lifecycle phase of a run.</summary>
internal enum RunPhase
{
    /// <summary>No run exists.</summary>
    Idle,

    /// <summary>The run accepts work and joins.</summary>
    Active,

    /// <summary>No node is running, the terminal event is being emitted, and no further work is admitted.</summary>
    Completing,
}
