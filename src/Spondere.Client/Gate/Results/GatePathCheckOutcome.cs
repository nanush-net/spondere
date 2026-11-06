namespace Spondere.Client.Gate;

/// <summary>The outcome of one envelope touch check.</summary>
/// <remarks>
/// Two denial states: a user-authored denial is reportable to tool code; a hidden denial must never be reported and
/// collapses to absence in the capability. The classification comes from the compiled envelope's denial provenance.
/// </remarks>
internal enum GatePathCheckOutcome
{
    /// <summary>The touch is allowed.</summary>
    Permitted,

    /// <summary>A user-authored rule or grant-set gap denied the touch.</summary>
    DeniedByUserPolicy,

    /// <summary>An admin-delivered floor denied the touch; the capability reports absence.</summary>
    Hidden,
}
