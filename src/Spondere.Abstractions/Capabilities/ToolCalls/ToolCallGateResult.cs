namespace Spondere.Abstractions.Capabilities.ToolCalls;

public record ToolCallGateResult()
{
    public required ToolCallOutcome Outcome  { get; init; }

    ///<summary>The result of the tool call</summary>
    /// <remarks>On Success: tool output, On Fail: tool error, On End Run: leave an empty string </remarks>
    public required string ToolCallResult  { get; init; }

    public static ToolCallGateResult Succeeded(string toolOutput) => new()
    {
        Outcome = ToolCallOutcome.Succeeded,
        ToolCallResult = toolOutput
    };

    public static ToolCallGateResult Failed(string reason) => new()
    {
        Outcome = ToolCallOutcome.Failed,
        ToolCallResult = reason
    };

    public static ToolCallGateResult Denied(string reason) => new()
    {
        Outcome = ToolCallOutcome.Failed,
        ToolCallResult = reason
    };

    public static ToolCallGateResult EndRun(string reason) => new()
    {
        Outcome = ToolCallOutcome.EndRun,
        ToolCallResult = reason
    };
}

