namespace Spondere.Client.Gate;

/// <summary>The path permissions the gate produced for one tool call.</summary>
/// <remarks>A capability checks every path it touches against the envelope before the touch.</remarks>
// placeholder: the compiled members land with the path evaluator batch
internal sealed class GatePathScopeEnvelope
{
    /// <summary>Reports one path touch's check outcome.</summary>
    /// <remarks>Applies the same rules as the gate's single-path check, with the denial's provenance.</remarks>
    /// <param name="path">The path being touched.</param>
    /// <param name="gatePathAction">The gatePathAction the touch performs.</param>
    /// <returns>Permitted, or the denial state.</returns>
    internal GatePathCheckOutcome Check(string path, GatePathAction gatePathAction) => throw new NotImplementedException();
}
