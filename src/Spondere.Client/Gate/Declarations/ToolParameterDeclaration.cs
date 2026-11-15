namespace Spondere.Client.Gate;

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
internal sealed class ToolParameterDeclaration
{
    /// <summary>Creates a declaration for one tool parameter.</summary>
    /// <param name="parameterName">Name of the tool parameter the declaration covers. Cannot be null.</param>
    /// <param name="resource">Resource type owning the parameter. Cannot be null.</param>
    /// <param name="actions">Verbs the tool performs on the parameter, drawn from the resource's verb vocabulary. Cannot be null or empty.</param>
    /// <param name="pathScope">Whether the parameter names one path or a scope root.</param>
    internal ToolParameterDeclaration(
        string parameterName,
        string resource,
        IReadOnlyList<string> actions,
        GatePathScope pathScope)
    {
        ParameterName = parameterName;
        Resource = resource;
        Actions = actions;
        PathScope = pathScope;
    }

    /// <summary>Name of the tool parameter the declaration covers.</summary>
    internal string ParameterName { get; }

    /// <summary>Resource type owning the parameter.</summary>
    internal string Resource { get; }

    /// <summary>
    /// Verbs the tool performs on the parameter, as names drawn from the resource's verb vocabulary.
    /// </summary>
    /// <remarks>
    /// The evaluator parses the names at evaluation, ignoring case. A name the vocabulary does not know denies the
    /// call.
    /// </remarks>
    internal IReadOnlyList<string> Actions { get; }

    /// <summary>Whether the parameter names one path or a scope root.</summary>
    internal GatePathScope PathScope { get; }
}
