namespace Spondere.Abstractions.Types;

// D-GE-057: discovery interface, parallel to INode. Plugin authors implement
// this; the engine scans for it (future, same mechanism as node DLL scan).
// For alpha, manual registration at the composition root.
public interface ITypeProvider
{
    TypeDefinition Definition { get; }

    ITypeValidator? Validator { get; }
}