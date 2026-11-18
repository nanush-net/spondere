namespace Spondere.Abstractions.Tools;

public interface ITool
{
    ToolDescriptor Descriptor { get; }

    public Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken);
}
