namespace Spondere.Client.Config;

/// <summary>One issue from config surface extraction or config validation.</summary>
/// <remarks>
/// Typed and message-carrying, keyed by the node id and input name joined by a dot, or by the node id alone
/// for a node-level issue. The UI maps an issue to its form field directly.
/// </remarks>
public sealed record ConfigIssue
{
    /// <summary>The config key the issue is about.</summary>
    /// <value>The node id and input name joined by a dot, or the node id for a node-level issue.</value>
    public string Key { get; }

    /// <summary>The kind of issue.</summary>
    /// <value>A stable name, for example "missing-required-input" or "pool-validation-failed".</value>
    public string IssueType { get; }

    /// <summary>The message shown for the issue.</summary>
    public string Message { get; }

    /// <summary>Creates a config issue.</summary>
    /// <param name="key">Config key the issue is about.</param>
    /// <param name="issueType">Kind of issue.</param>
    /// <param name="message">Message shown for the issue.</param>
    public ConfigIssue(string key, string issueType, string message)
    {
        Key = key;
        IssueType = issueType;
        Message = message;
    }
}
