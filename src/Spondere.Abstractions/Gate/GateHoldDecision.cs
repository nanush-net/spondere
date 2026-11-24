namespace Spondere.Abstractions.Gate;

/// <summary>The decision a hold's resolution carries.</summary>
public enum GateHoldDecision
{
    /// <summary>The user approved this one call.</summary>
    Approve,

    /// <summary>The user approved every call in the stream for the rest of the run.</summary>
    ApproveStream,

    /// <summary>The user denied the call.</summary>
    Deny,

    /// <summary>The user ended the run; terminal, never reaches a pipeline stage.</summary>
    EndRun,
}
