using System.Text;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

public class WriteTextFileTool : ITool
{
    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "write_text_file",
        DisplayName: "Write Text File",
        Description: "Write a text file, creating or overwriting it",
        Parameters:
        [
            new ToolParameterDeclaration("path", "The path of the text file", typeof(string).FullName!, true, ResourceTypes.Path, "write"),
            new ToolParameterDeclaration("content", "The text content to write", typeof(string).FullName!, true)
        ],
        Category: "Filesystem",
        Capabilities: Capability.Use<IFileSystemAccess>()
        );

    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        ToolParameterReader reader = new ToolParameterReader(toolContext.ParameterValues)
            .GetRequired("path", out string path)
            .GetRequired("content", out string content);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        if (!toolContext.TryGetCapability(out IFileSystemAccess? fsAccess))
            return ToolResult.Fail("could not get the FileSystemAccess capability");

        byte[] bytes = Encoding.UTF8.GetBytes(content);
        FSAccessResult fsResult = await fsAccess!.WriteAsync(path, bytes, append: false, cancellationToken: cancellationToken);

        if (fsResult.Outcome != FSAccessOutcome.Succeeded)
            return ToolResult.Fail(fsResult.Message);

        return ToolResult.Success($"Wrote {bytes.Length} bytes to {path}");
    }
}
