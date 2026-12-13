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
/// <param name="ParameterName">The parameter's name, as the tool call names it.</param>
/// <param name="Description">The parameter's description, as shown to the model.</param>
/// <param name="ValueType">The parameter's value type. A CLR type name for scalar values, or <c>"array"</c> for an array of objects whose shape is carried by <see cref="Children"/>.</param>
/// <param name="Required">Whether the parameter must be present.</param>
/// <param name="Resource">The resource type the parameter acts on, for the gate. Null for a parameter the gate has no rule for.</param>
/// <param name="Action">The action the parameter authorizes on the resource, for the gate.</param>
/// <param name="Children">The nested parameter declarations, for an <c>"array"</c>-typed parameter whose elements are objects. Null for scalar and flat parameters.</param>
public sealed record ToolParameterDeclaration(
    string ParameterName,
    string Description,
    string ValueType,
    bool Required = true,
    string? Resource = null,
    string? Action = null,
    IReadOnlyList<ToolParameterDeclaration>? Children = null);
