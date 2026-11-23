using System.Text;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

public class ReadFileTool : ITool
{
    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "read_text_file",
        DisplayName: "Read Text File",
        Description: "Read a text file",
        Parameters:
        [
            new ToolParameterDeclaration("path", "The path of the file", typeof(string).FullName!,true, ResourceTypes.Path, "read"),
            new ToolParameterDeclaration("start_line", "The line to start read from (inclusive)", typeof(int).FullName!,false),
            new ToolParameterDeclaration("end_line", "The line to end the read at (inclusive)", typeof(int).FullName!,false)
        ],
        Capabilities: Capability.Use<IFileSystemAccess>()
        );

    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        ToolParameterReader reader = new ToolParameterReader(toolContext.ParameterValues)
            .GetRequired("path", out string path)
            .GetOptional("start_line", out int? startLine)
            .GetOptional("end_line", out int? endLine);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        if (!toolContext.TryGetCapability(out IFileSystemAccess? fsAccess))
            return ToolResult.Fail("could not get the FileSystemAccess capability");

        FSAccessResult<ReadOnlyMemory<byte>> fsResult = await fsAccess!.ReadAsync(path, cancellationToken: cancellationToken);
        if(fsResult.Outcome != FSAccessOutcome.Succeeded)
            return ToolResult.Fail(fsResult.Message);

        ReadOnlyMemory<byte> bytes = fsResult.Value;
        string text = Encoding.UTF8.GetString(bytes.Span);
        string[] lines = text.Split(Environment.NewLine);

        int start = startLine ?? 0;
        int end = endLine ?? text.Length - 1;

        if (start < 0) start = 0;
        if (end >= lines.Length) end = lines.Length - 1;

        if (start > end)
            return ToolResult.Fail("read range is invalid because start_line is after end_line");

        string selected = string.Join(Environment.NewLine, lines[start..(end + 1)]);
        return ToolResult.Success(selected);
    }
}
