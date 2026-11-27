using System.Text.Json.Serialization;

namespace Spondere.Abstractions.Tools;

/// <summary>A tool's declaration: identity, parameters, and runtime capabilities.</summary>
/// <param name="ToolName">The tool's registered name.</param>
/// <param name="DisplayName">The name the UI shows for the tool.</param>
/// <param name="Description">What the tool does.</param>
/// <param name="Parameters">The tool's declared parameters, or null when the tool takes none.</param>
/// <param name="Category">The group the tool belongs to in the UI.</param>
/// <param name="Capabilities">The capabilities the tool requires, or null when it requires none. Not serialized: runtime metadata only.</param>
public sealed record ToolDescriptor(
    string ToolName,
    string DisplayName,
    string Description,
    IReadOnlyList<ToolParameterDeclaration>? Parameters,
    string Category,
    [property: JsonIgnore] IReadOnlyList<Type>? Capabilities = null);
