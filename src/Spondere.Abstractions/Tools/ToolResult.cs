using Spondere.Abstractions.Content;
using Spondere.Abstractions.Inference;

namespace Spondere.Abstractions.Tools;

public sealed record ToolResult
{
    public required bool IsSuccess { get; init; }
    public required IReadOnlyList<ToolResultContent> Content { get; init; }

    public static ToolResult Success(string content) => new()
    {
        IsSuccess = true,
        Content = [ToolResultContent.FromText(content)]
    };

    public static ToolResult Success(IReadOnlyList<ToolResultContent> content) => new()
    {
        IsSuccess = true,
        Content = content
    };

    public static ToolResult Fail(string reason) => new()
    {
        IsSuccess = false,
        Content = [ToolResultContent.FromText(reason)]
    };

    public static ToolResult Fail(IReadOnlyList<ToolResultContent> content) => new()
    {
        IsSuccess = false,
        Content = content
    };
}
