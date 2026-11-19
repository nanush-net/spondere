namespace Spondere.Abstractions.Capabilities.ToolCalls;

public record ToolCallGateResult()
{
    public required ToolCallOutcome Outcome  { get; init; }

    ///<summary>The result of the tool call</summary>
    /// <remarks>On Success: tool output, On Fail: tool error, On End Run: leave an empty string </remarks>
    public required string ToolCallResult  { get; init; }
}

