using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

// Shared mapping for the two transfer tools (copy_file, move_file): both produce a
// FileSystemTransferResult and report it the same way.
internal static class ToolsHelpers
{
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
