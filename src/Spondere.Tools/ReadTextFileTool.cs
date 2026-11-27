using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

public class ReadTextFileTool : ITool
{
    private readonly bool _readTextFileIncludeLineNumbers;

    /// <summary>Creates the tool.</summary>
    /// <param name="readTextFileIncludeLineNumbers">Whether output lines are prefixed with their 1-based file line number.</param>
    public ReadTextFileTool(bool readTextFileIncludeLineNumbers)
    {
        _readTextFileIncludeLineNumbers = readTextFileIncludeLineNumbers;
    }

    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "read_text_file",
        DisplayName: "Read Text File",
        Description: "Read a text file",
        Parameters:
        [
            new ToolParameterDeclaration("path", "The path of the text file", typeof(string).FullName!,true, ResourceTypes.Path, "read"),
            new ToolParameterDeclaration("start_line", "The 1-based line to start read from (inclusive). Defaults to 1", typeof(int).FullName!,false),
            new ToolParameterDeclaration("end_line", "The 1-based line to end the read at (inclusive). Defaults to the last line", typeof(int).FullName!,false)
        ],
        Category: "Filesystem",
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
        if (!TextFileDecoder.TryDecodeTextFile(bytes, out string text, out string? decodeError))
            return ToolResult.Fail(decodeError!);

        string[] lines = ToolsHelpers.SplitLines(text);

        int start = (startLine ?? 1) - 1;
        int end = (endLine ?? lines.Length) - 1;

        if (start < 0) start = 0;
        if (end >= lines.Length) end = lines.Length - 1;

        if (start > end)
            return ToolResult.Fail("read range is invalid because start_line is after end_line");

        string selected = _readTextFileIncludeLineNumbers
            ? string.Join('\n', lines[start..(end + 1)].Select((line, index) => $"{start + index + 1}: {line}"))
            : string.Join('\n', lines[start..(end + 1)]);
        return ToolResult.Success(selected);
    }
}
