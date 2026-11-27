using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

public class MoveFileTool : ITool
{
    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "move_file",
        DisplayName: "Move File",
        Description: "Move a file or directory",
        Parameters:
        [
            new ToolParameterDeclaration("source", "The source(from) path", typeof(string).FullName!, true, ResourceTypes.Path, "write"),
            new ToolParameterDeclaration("target", "The target(to) path", typeof(string).FullName!, true, ResourceTypes.Path, "write"),
            new ToolParameterDeclaration("overwrite", "Whether to replace an existing destination. Defaults to false", typeof(bool).FullName!, false)
        ],
        Category: "Filesystem",
        Capabilities: Capability.Use<IFileSystemAccess>()
        );

    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        ToolParameterReader reader = new ToolParameterReader(toolContext.ParameterValues)
            .GetRequired("source", out string source)
            .GetRequired("target", out string target)
            .GetOptional("overwrite", out bool? overwrite);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        if (!toolContext.TryGetCapability(out IFileSystemAccess? fsAccess))
            return ToolResult.Fail("could not get the FileSystemAccess capability");

        FileSystemTransferResult transfer = await fsAccess!.MoveAsync(source, target, overwrite ?? false, cancellationToken);
        return ToolsHelpers.Map(transfer);
    }
}
