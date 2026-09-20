namespace Spondere.Config;

// One keyed issue from config surface extraction or config validation
// (D-CS-030). Typed, message-carrying, keyed by <node-id>.<input-name>
// (port-level) or node id (node-level). The UI maps issues to form
// fields directly. IssueType discriminates the kind of issue.
public sealed record ConfigIssue
{
    public string Key { get; }

    public string IssueType { get; }

    public string Message { get; }

    public ConfigIssue(string key, string issueType, string message)
    {
        Key = key;
        IssueType = issueType;
        Message = message;
    }
}