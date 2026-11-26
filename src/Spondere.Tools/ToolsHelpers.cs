using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

// Shared mapping for the tools that produce a FileSystemTransferResult (copy_file, move_file, delete_file).
internal static class ToolsHelpers
{
    public static string[] SplitLines(string text)
        => text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    public static ToolResult Map(FileSystemTransferResult transfer)
    {
        if (transfer.Outcome != FSAccessOutcome.Succeeded)
            return ToolResult.Fail(transfer.Message);

        string message = string.IsNullOrEmpty(transfer.Message) ? "Transfer completed" : transfer.Message;
        if (transfer.SkippedByPolicy > 0)
            message += $" ({transfer.SkippedByPolicy} path(s) skipped by policy)";

        return ToolResult.Success(message);
    }
}
