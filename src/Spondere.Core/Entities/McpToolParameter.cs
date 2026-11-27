namespace Spondere.Core.Entities;

/// <summary>One parameter of an MCP tool, as discovered from the server's schema.</summary>
public sealed record McpToolParameter
{
    /// <summary>The parameter's name, as the MCP schema reports it.</summary>
    public string ParameterName { get; }

    /// <summary>The parameter's description, as the MCP schema reports it.</summary>
    public string Description { get; }

    /// <summary>The parameter's .NET type name, mapped from the JSON Schema type.</summary>
    public string ValueType { get; }

    /// <summary>Whether the MCP schema marks the parameter as required.</summary>
    public bool Required { get; }

    /// <summary>The resource type the parameter's value designates.</summary>
    /// <value>Null when the parameter is unmapped.</value>
    public string? Resource { get; }

    /// <summary>The action the tool performs on the resource.</summary>
    /// <value>Null when <see cref="Resource"/> is null. For a path resource: "read" or "write".</value>
    public string? Action { get; }

    /// <summary>Creates an MCP tool parameter.</summary>
    /// <param name="parameterName">The parameter's name, as the MCP schema reports it.</param>
    /// <param name="description">The parameter's description, as the MCP schema reports it.</param>
    /// <param name="valueType">The parameter's .NET type name, mapped from the JSON Schema type.</param>
    /// <param name="required">Whether the MCP schema marks the parameter as required.</param>
    /// <param name="resource">The resource type the parameter's value designates, or null when unmapped.</param>
    /// <param name="action">The action on the resource, or null when <paramref name="resource"/> is null.</param>
    public McpToolParameter(
        string parameterName,
        string description,
        string valueType,
        bool required,
        string? resource = null,
        string? action = null)
    {
        ParameterName = parameterName;
        Description = description;
        ValueType = valueType;
        Required = required;
        Resource = resource;
        Action = action;
    }
}
