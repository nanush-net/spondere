namespace Spondere.Abstractions.Types;

// D-GE-015: system resources are pooled, and pooled items auto-surface. The
// surfacing decision is what this axis carries: Auto means the type surfaces
// itself (L3); Authored means the graph author decides (L2, D-GE-011). None
// means the type does not surface (ActivationSignal, VariableType). The
// value kind - pool reference vs free-form - lives on TypeDefinition's
// SupportsPool / SupportsFreeForm booleans, not here.
public enum Surfacing
{
    None,
    Auto,
    Authored
}