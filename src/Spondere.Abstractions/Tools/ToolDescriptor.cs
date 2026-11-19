namespace Spondere.Abstractions.Tools;

public sealed record ToolDescriptor(
    string ToolName,
    string DisplayName,
    string Description,
    IReadOnlyList<ToolParameterDeclaration>? Parameters,
    IReadOnlyList<Type>? Capabilities = null);
