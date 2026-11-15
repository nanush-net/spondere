namespace Spondere.Client.Policy;

/// <summary>The restriction a tool row carries.</summary>
/// <remarks>
/// A row is one stored policy entry: a tool name together with its restriction. The
/// tools section holds one row per restricted tool.
/// <para>
/// Rows restrict the instance's configured tools. A tool outside the
/// configured set is never offered, and a call to it denies. Within the
/// configured set, a tool with no row is allowed. Allow is the absence of a
/// row rather than a value. The strictest restriction across scopes wins, so
/// narrowing holds: deny over hitl over no row.
/// </para>
/// <para>
/// A denied tool is excluded from the tool list the model sees; a deny at the
/// gate on a call to it is defense in depth.
/// </para>
/// </remarks>
internal enum ToolRestriction
{
    /// <summary>The tool is excluded from the tool list, and a call to it is denied.</summary>
    Deny,

    /// <summary>The tool is offered, and a call to it is held for a human resolution.</summary>
    Hitl,
}
