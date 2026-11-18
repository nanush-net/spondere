namespace Spondere.Abstractions.Tools;

public sealed record ToolResult
{
    public required bool IsSuccess { get; init; }
    public required string Content  { get; init; }

    public static ToolResult Success(string content) => new()
    {
        IsSuccess = true,
        Content = content
    };

    public static ToolResult Fail(string reason) => new()
    {
        IsSuccess = false,
        Content = reason
    };
}
