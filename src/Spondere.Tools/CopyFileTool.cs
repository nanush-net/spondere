using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

public class CopyFileTool : ITool
{
    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "copy_file",
        DisplayName: "Copy File",
        Description: "Copy a file or directory",
        Parameters:
        [
            new ToolParameterDeclaration("source", "The source(from) path", typeof(string).FullName!, true, ResourceTypes.Path, "read"),
            new ToolParameterDeclaration("target", "The target(to) path", typeof(string).FullName!, true, ResourceTypes.Path, "write"),
            new ToolParameterDeclaration("recursive", "Whether a directory copy includes its tree. Defaults to true", typeof(bool).FullName!, false)
        ],
        Category: "Filesystem",
        Capabilities: Capability.Use<IFileSystemAccess>()
        );

    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        ToolParameterReader reader = new ToolParameterReader(toolContext.ParameterValues)
            .GetRequired("source", out string source)
            .GetRequired("target", out string target)
            .GetOptional("recursive", out bool? recursive);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        if (!toolContext.TryGetCapability(out IFileSystemAccess? fsAccess))
            return ToolResult.Fail("could not get the FileSystemAccess capability");

        bool effectiveRecursive = recursive ?? true;

        FileSystemTransferResult transfer = await fsAccess!.CopyAsync(source, target, effectiveRecursive, cancellationToken);
        return ToolsHelpers.Map(transfer);
    }
}
