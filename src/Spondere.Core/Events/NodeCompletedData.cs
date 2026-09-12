namespace Spondere.Core.Events;

public sealed record NodeCompletedData
{
    public string Status { get; }

    public string? Reason { get; }

    public NodeCompletedData(string status, string? reason)
    {
        Status = status;
        Reason = reason;
    }
}