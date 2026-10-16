namespace Spondere.Core.Events;

/// <summary>The payload of a node-completed event.</summary>
public sealed record NodeCompletedData
{
    /// <summary>The node's terminal status.</summary>
    /// <value>"completed" or "failed".</value>
    public string Status { get; }

    /// <summary>The reason the node failed.</summary>
    /// <value>Set on a failure; null on a completion.</value>
    public string? Reason { get; }

    /// <summary>Creates the payload for a node-completed event.</summary>
    /// <param name="status">The node's terminal status.</param>
    /// <param name="reason">Reason for a failure, or null.</param>
    public NodeCompletedData(string status, string? reason)
    {
        Status = status;
        Reason = reason;
    }
}
