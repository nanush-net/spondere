namespace Spondere.Client.Policy;

/// <summary>The budget a stream resolves to, as the gate consumes it.</summary>
/// <remarks>
/// One total channel plus one channel per budgeted tool. The config chain computes these values; the provider
/// gathers them; the gate enforces them. The provider never computes a limit and never decrements a counter.
/// <para>
/// A stream override replaces the whole map rather than merging into it.
/// </para>
/// </remarks>
internal sealed class BudgetPolicy
{
    /// <summary>Creates a stream's budget.</summary>
    /// <param name="total">The channel that counts every call on the stream.</param>
    /// <param name="tools">One channel per budgeted tool, keyed by tool name.</param>
    internal BudgetPolicy(BudgetChannel total, IReadOnlyDictionary<string, BudgetChannel> tools)
    {
        Total = total;
        Tools = tools;
    }

    /// <summary>The channel that counts every tool call on the stream.
    /// for any tool that doesn't have its own budget entry.</summary>
    internal BudgetChannel Total { get; }

    /// <summary>One channel per budgeted tool, keyed by tool name.</summary>
    /// <value>Empty when no tool carries a budget of its own. Never null.</value>
    internal IReadOnlyDictionary<string, BudgetChannel> Tools { get; }
}

/// <summary>One budget channel: its limit and the rule its exhaustion applies.</summary>
internal sealed class BudgetChannel
{
    /// <summary>Creates a budget channel.</summary>
    /// <param name="limit">The units the channel holds, or null when the channel holds no budget.</param>
    /// <param name="rule">The rule the channel applies when its units are spent.</param>
    internal BudgetChannel(int? limit, BudgetRule rule)
    {
        Limit = limit;
        Rule = rule;
    }

    /// <summary>The units the channel holds, or null when the channel holds no budget.</summary>
    internal int? Limit { get; }

    /// <summary>The rule the channel applies when its units are spent.</summary>
    internal BudgetRule Rule { get; }
}

/// <summary>The rule a budget channel applies when its units are spent.</summary>
/// <remarks>Allow means the channel holds no budget, so it never exhausts.</remarks>
internal enum BudgetRule
{
    /// <summary>No limit applies; the channel never exhausts.</summary>
    Allow,

    /// <summary>The call is denied when the channel is spent.</summary>
    Deny,

    /// <summary>The call is held for a human resolution when the channel is spent.</summary>
    Hitl,

    /// <summary>The run ends when the channel is spent.</summary>
    EndRun,
}
