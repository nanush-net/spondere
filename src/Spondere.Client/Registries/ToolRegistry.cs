using Spondere.Abstractions.Tools;

namespace Spondere.Client.Registries;

internal sealed class ToolRegistry
{
    private readonly Dictionary<string, ITool> _tools = new(StringComparer.Ordinal);

    public void Register(ITool tool) => _tools[tool.Descriptor.ToolName] = tool;

    /// <summary>Removes a tool from the registry.</summary>
    /// <param name="toolName">The registered name of the tool to remove.</param>
    /// <returns>True when a tool was removed; false when no tool held the name.</returns>
    public bool Unregister(string toolName) => _tools.Remove(toolName);

    public ToolDescriptor? GetDescriptor(string toolName) =>
        _tools.TryGetValue(toolName, out var tool) ? tool.Descriptor : null;

    public IReadOnlyList<ToolDescriptor> GetDescriptors(IReadOnlyList<string> toolNames) =>
        toolNames.Where(name => _tools.ContainsKey(name)).Select(name => _tools[name].Descriptor).ToList();

    public IReadOnlyList<ToolDescriptor> GetAllDescriptors() =>
        _tools.Values.Select(t => t.Descriptor).ToList();

    public ITool? GetTool(string toolName) => _tools.GetValueOrDefault(toolName);
    public bool TryGetTool(string toolName, out ITool? tool) => _tools.TryGetValue(toolName, out tool);
}


