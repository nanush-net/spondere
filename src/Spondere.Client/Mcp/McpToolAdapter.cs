using Spondere.Abstractions.Tools;
using Spondere.Core.Entities;

namespace Spondere.Client.Mcp;

/// <summary>Adapts an MCP tool definition into a tool the client can register and dispatch.</summary>
internal sealed class McpToolAdapter : ITool
{
    private readonly McpToolDefinition _definition;
    private readonly IMcpTransport _transport;
    private readonly ToolDescriptor _descriptor;

    /// <summary>Creates the adapter.</summary>
    /// <param name="definition">The tool definition to adapt.</param>
    /// <param name="transport">The transport used to reach the owning MCP server.</param>
    public McpToolAdapter(McpToolDefinition definition, IMcpTransport transport)
    {
        _definition = definition;
        _transport = transport;
        _descriptor = new ToolDescriptor(
            ToolName: _definition.ToolName,
            DisplayName: _definition.DisplayName,
            Description: _definition.Description,
            Parameters: _definition.Parameters
                .Select(p => new ToolParameterDeclaration(
                    p.ParameterName,
                    p.Description,
                    p.ValueType,
                    p.Required,
                    p.Resource,
                    p.Action))
                .ToList(),
            Category: _definition.Category);
    }

    /// <inheritdoc />
    public ToolDescriptor Descriptor => _descriptor;

    /// <inheritdoc />
    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        var arguments = (IReadOnlyDictionary<string, object?>)toolContext.ParameterValues;
        var result = await _transport.CallToolAsync(_definition.McpToolName, arguments, cancellationToken);

        if (!result.Success)
            return ToolResult.Fail($"{result.Summary}: {result.Detail}, {result.ResolutionTip}");

        if (result.Value is null)
            return ToolResult.Fail("The MCP server returned no result.");

        if (result.Value.IsError)
            return ToolResult.Fail(result.Value.Content);

        return ToolResult.Success(result.Value.Content);
    }
}
