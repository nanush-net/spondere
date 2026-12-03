using Spondere.Abstractions.Tools;

namespace Spondere.Abstractions.Capabilities.ToolCalls;

public record ToolCallGateResult()
{
    public required ToolCallOutcome Outcome  { get; init; }

    ///<summary>The result of the tool call</summary>
    /// <remarks>On Success: the tool's output parts, On Fail: the error as a text part, On End Run: empty.</remarks>
    public required IReadOnlyList<ToolResultContent> ToolCallResult  { get; init; }

    public static ToolCallGateResult Succeeded(IReadOnlyList<ToolResultContent> content) => new()
    {
        Outcome = ToolCallOutcome.Succeeded,
        ToolCallResult = content
    };

    public static ToolCallGateResult Succeeded(string toolOutput) =>
        Succeeded([ToolResultContent.FromText(toolOutput)]);

    public static ToolCallGateResult Failed(IReadOnlyList<ToolResultContent> content) => new()
    {
        Outcome = ToolCallOutcome.Failed,
        ToolCallResult = content
    };

    public static ToolCallGateResult Failed(string reason) =>
        Failed([ToolResultContent.FromText(reason)]);

    public static ToolCallGateResult Denied(IReadOnlyList<ToolResultContent> content) => new()
    {
        Outcome = ToolCallOutcome.Failed,
        ToolCallResult = content
    };

    public static ToolCallGateResult EndRun() => new()
    {
        Outcome = ToolCallOutcome.EndRun,
        ToolCallResult = []
    };
}
