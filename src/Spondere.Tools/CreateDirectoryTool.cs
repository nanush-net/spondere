using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

public class CreateDirectoryTool : ITool
{
    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "create_directory",
        DisplayName: "Create Directory",
        Description: "Create a directory, including any missing levels above it",
        Parameters:
        [
            new ToolParameterDeclaration("path", "The path of the directory to create", typeof(string).FullName!, true, ResourceTypes.Path, "write")
        ],
        Category: "Filesystem",
        Capabilities: Capability.Use<IFileSystemAccess>()
        );

    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        ToolParameterReader reader = new ToolParameterReader(toolContext.ParameterValues)
            .GetRequired("path", out string path);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        if (!toolContext.TryGetCapability(out IFileSystemAccess? fsAccess))
            return ToolResult.Fail("could not get the FileSystemAccess capability");

        FSAccessResult fsResult = await fsAccess!.CreateDirectoryAsync(path, cancellationToken);

        if (fsResult.Outcome != FSAccessOutcome.Succeeded)
            return ToolResult.Fail(fsResult.Message);

        return ToolResult.Success($"Directory ready: {path}");
    }
}
