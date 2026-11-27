using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

public class DeleteFileTool : ITool
{
    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "delete_file",
        DisplayName: "Delete File",
        Description: "Delete a file or directory",
        Parameters:
        [
            new ToolParameterDeclaration("path", "The path to delete (file or directory)", typeof(string).FullName!, true, ResourceTypes.Path, "write"),
            new ToolParameterDeclaration("recursive", "Must be true when deleting a directory. Defaults to false", typeof(bool).FullName!, true)
        ],
        Category: "Filesystem",
        Capabilities: Capability.Use<IFileSystemAccess>()
        );

    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        ToolParameterReader reader = new ToolParameterReader(toolContext.ParameterValues)
            .GetRequired("path", out string path)
            .GetRequired("recursive", out bool recursive);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        if (!toolContext.TryGetCapability(out IFileSystemAccess? fsAccess))
            return ToolResult.Fail("could not get the FileSystemAccess capability");

        FileSystemTransferResult transfer = await fsAccess!.DeleteAsync(path, recursive, cancellationToken);
        return ToolsHelpers.Map(transfer);
    }
}
