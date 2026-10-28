namespace Spondere.Abstractions.Ports;

/// <summary>A port in the data model, as consumed by the engine, the validator, and the client.</summary>
/// <remarks>
/// A node produces these through a port handle's <c>ToDescriptor</c> method. The wire type name is what
/// connection validation matches on.
/// </remarks>
/// <param name="Name">The port's name.</param>
/// <param name="TypeName">The port's wire type name.</param>
/// <param name="Direction">The port's direction.</param>
/// <param name="Convergence">How the port converges values from multiple connected sources. Applies to an input port.</param>
/// <param name="PersistAcrossRuns">Whether the port's buffered value survives a completed run. Applies to an input port.</param>
/// <param name="Required">Whether the node requires a value on the port. Applies to an input port.</param>
/// <param name="Tooltip">What the port carries, as the canvas shows it on hover. Empty when the port declares no hint.</param>
public sealed record PortDescriptor(
    string Name,
    string TypeName,
    PortDirection Direction,
    ConvergenceSemantics Convergence = ConvergenceSemantics.And,
    bool PersistAcrossRuns = false,
    bool Required = true,
    string Tooltip = "");
