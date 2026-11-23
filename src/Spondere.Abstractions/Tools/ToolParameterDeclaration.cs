namespace Spondere.Abstractions.Tools;

/// <summary>Declares one tool parameter's resource footprint for the gate.</summary>
/// <remarks>
/// Native tools declare their parameters in code; MCP tools carry the declarations as configuration data. The gate
/// groups each declared parameter by its resource type and enforces exactly what the declaration names - no more,
/// no less.
/// <para>
/// Assumption: the declaration is Path-shaped until a second declared resource type exists. The generalization to
/// other resource types is that resource's design work.
/// </para>
/// </remarks>
public sealed record ToolParameterDeclaration(
    string ParameterName,
    string Description,
    string ValueType,
    bool Required = true,
    string? Resource = null,
    string? Action = null);
