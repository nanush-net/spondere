namespace Spondere.Client.Gate;

/// <summary>Declares one tool parameter's resource footprint for the gate.</summary>
/// <remarks>
/// Native tools declare mappings in code; MCP tools carry them as configuration data. The gate routes each
/// declared resource to its evaluator and enforces exactly what the mapping says - no more, no less.
/// </remarks>
internal sealed class GateMapping
{
    /// <summary>Creates a mapping for one tool parameter.</summary>
    /// <param name="parameter">Name of the tool parameter the mapping declares. Cannot be null.</param>
    /// <param name="resource">Resource type owning the parameter. Cannot be null.</param>
    /// <param name="actions">Verbs the tool performs on the parameter. Cannot be null or empty.</param>
    /// <param name="policyContext">Rule set the parameter evaluates against, or null for the default FS rules.</param>
    /// <param name="pathScope">Whether the parameter names one path or a scope root.</param>
    internal GateMapping(
        string parameter,
        string resource,
        IReadOnlyList<string> actions,
        string? policyContext,
        GatePathScope pathScope)
    {
        Parameter = parameter;
        Resource = resource;
        Actions = actions;
        PolicyContext = policyContext;
        PathScope = pathScope;
    }

    /// <summary>Name of the tool parameter the mapping declares.</summary>
    internal string Parameter { get; }

    /// <summary>Resource type owning the parameter.</summary>
    internal string Resource { get; }

    /// <summary>Verbs the tool performs on the parameter.</summary>
    internal IReadOnlyList<string> Actions { get; }

    /// <summary>Rule set the parameter evaluates against, or null for the default FS rules.</summary>
    internal string? PolicyContext { get; }

    /// <summary>Whether the parameter names one path or a scope root.</summary>
    internal GatePathScope PathScope { get; }
}
