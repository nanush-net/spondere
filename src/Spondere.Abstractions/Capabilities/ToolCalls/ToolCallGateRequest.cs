namespace Spondere.Abstractions.Capabilities.ToolCalls;

public record ToolCallGateRequest()
{
    public required string ToolName  { get; init; }
    ///<summary>Tool request arguments as json</summary>
    public string? Arguments  { get; init; }
    public required string StreamId  { get; init; }
}
