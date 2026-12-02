using System.Text;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

/// <summary>Finds the first occurrence of a literal string in a file and replaces it, reporting any remaining matches.</summary>
public class ReplaceTextTool : ITool
{
    private readonly int _maxFileSizeBytes;

    /// <summary>Creates the tool.</summary>
    /// <param name="maxFileSizeBytes">Files larger than this are rejected before any read.</param>
    public ReplaceTextTool(int maxFileSizeBytes)
    {
        _maxFileSizeBytes = maxFileSizeBytes;
    }

    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "replace_text",
        DisplayName: "Replace Text",
        Description: "Replace the first occurrence of a literal string in a file, reporting any remaining matches",
        Parameters:
        [
            new ToolParameterDeclaration("path", "The path of the file to modify", typeof(string).FullName!, true, ResourceTypes.Path, "write"),
            new ToolParameterDeclaration("find", "The literal text to find", typeof(string).FullName!, true),
            new ToolParameterDeclaration("replacement", "The replacement text, may be empty to delete the match", typeof(string).FullName!, true)
        ],
        Category: "Filesystem",
        Capabilities: Capability.Use<IFileSystemAccess>()
        );

    /// <inheritdoc/>
    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        ToolParameterReader reader = new ToolParameterReader(toolContext.ParameterValues)
            .GetRequired("path", out string? path)
            .GetRequired("find", out string? find)
            .GetRequired("replacement", out string? replacement);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        if (find!.Length == 0)
            return ToolResult.Fail("'find' must not be empty");

        if (string.Equals(find, replacement, StringComparison.Ordinal))
            return ToolResult.Fail("'find' and 'replacement' are identical; nothing to do");

        if (!toolContext.TryGetCapability(out IFileSystemAccess? fsAccess))
            return ToolResult.Fail("could not get the FileSystemAccess capability");

        IFileSystemAccess fs = fsAccess!;

        FSAccessResult<FileSystemStatResult> statResult = await fs.StatAsync(path!, cancellationToken);
        if (statResult.Outcome != FSAccessOutcome.Succeeded)
            return ToolResult.Fail(statResult.Message);

        if (statResult.Value!.Kind != FileSystemEntryKind.File)
            return ToolResult.Fail($"{path} is not a file");

        if (statResult.Value.Size > _maxFileSizeBytes)
            return ToolResult.Fail($"{path} is {statResult.Value.Size} bytes, above the {_maxFileSizeBytes} byte limit");

        FSAccessResult<ReadOnlyMemory<byte>> readResult = await fs.ReadAsync(path!, -1, -1, cancellationToken);
        if (readResult.Outcome != FSAccessOutcome.Succeeded)
            return ToolResult.Fail(readResult.Message);

        if (!TextFileDecoder.TryDecodeTextFile(readResult.Value, out string text, out Encoding encoding, out string? decodeError))
            return ToolResult.Fail(decodeError!);

        int index = text.IndexOf(find, StringComparison.Ordinal);
        if (index < 0)
            return ToolResult.Success($"no matches found in {path}");

        int additional = 0;
        int scan = index + find.Length;
        while ((scan = text.IndexOf(find, scan, StringComparison.Ordinal)) >= 0)
        {
            additional++;
            scan += find.Length;
        }

        string result = string.Concat(text.AsSpan(0, index), replacement.AsSpan(), text.AsSpan(index + find.Length));
        byte[] bytes = encoding.GetBytes(result);

        FSAccessResult writeResult = await fs.WriteAsync(path!, bytes, append: false, cancellationToken: cancellationToken);
        if (writeResult.Outcome != FSAccessOutcome.Succeeded)
            return ToolResult.Fail(writeResult.Message);

        return ToolResult.Success(additional == 0
            ? $"Replaced 1 occurrence in {path}."
            : $"Replaced 1 occurrence in {path}. {additional} additional match(es) found - call again to replace the next one.");
    }
}
