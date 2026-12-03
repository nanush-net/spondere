using Spondere.Abstractions.Content;
using Spondere.Abstractions.Inference;

namespace Spondere.Abstractions.Tools;

public sealed record ToolResult
{
    public required bool IsSuccess { get; init; }
    public required IReadOnlyList<ContentPayload> Content { get; init; }

    public static ToolResult Success(string content) => new()
    {
        IsSuccess = true,
        Content = [ContentPayload.FromText(content)]
    };

    public static ToolResult Success(IReadOnlyList<ContentPayload> content) => new()
    {
        IsSuccess = true,
        Content = content
    };

    public static ToolResult Fail(string reason) => new()
    {
        IsSuccess = false,
        Content = [ContentPayload.FromText(reason)]
    };

    public static ToolResult Fail(IReadOnlyList<ContentPayload> content) => new()
    {
        IsSuccess = false,
        Content = content
    };
}
