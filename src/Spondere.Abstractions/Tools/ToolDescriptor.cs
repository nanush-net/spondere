using System.Text.Json.Serialization;

namespace Spondere.Abstractions.Tools;

public sealed record ToolDescriptor(
    string ToolName,
    string DisplayName,
    string Description,
    IReadOnlyList<ToolParameterDeclaration>? Parameters,
    [property: JsonIgnore] IReadOnlyList<Type>? Capabilities = null);
