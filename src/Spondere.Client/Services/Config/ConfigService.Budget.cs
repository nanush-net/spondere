using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Policy;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Config;

public sealed partial class ConfigService // Budget
{
    /// <summary>The reserved profile key for the budgets in the saved profile.</summary>
    /// <remarks>
    /// The budget is authored through the config surfaces and resolved from the effective profile, it is not derived from the graph.
    /// The profile validator exempts this "budget" key so a stored budget is not report as an unknown graph input.
    /// </remarks>
    internal const string BudgetConfigKey = "budget";

    /// <summary>A channel that holds no budget, so it never exhausts.</summary>
    private static readonly BudgetChannel NoBudget = new(null, BudgetRule.Allow);

    /// <summary>Resolves a stream's budget from its effective profile.</summary>
    /// <remarks>
    /// Reads the reserved budget key. An absent key means the stream holds no budget: one allow total channel and no
    /// tool channels. The key is not a config input, so resolution never surfaces it; the effective profile is read
    /// directly.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The stream's budget. Never null.</returns>
    /// <exception cref="InvalidOperationException">The stream or its instance does not resolve, or the budget value is malformed.</exception>
    internal async Task<BudgetPolicy> ResolveStreamBudgetAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        Instance instance = await GetStreamInstanceAsync(eventStreamId, cancellationToken);
        Profile effectiveProfile = await BuildStreamEffectiveProfileAsync(
            eventStreamId, instance.Profile, cancellationToken);

        if (!effectiveProfile.Values.TryGetValue(BudgetConfigKey, out ConfigEntry? entry))
            return new BudgetPolicy(NoBudget, new Dictionary<string, BudgetChannel>());

        return ParseBudgetPolicy(entry.Value);
    }

    /// <summary>Parses the budget value into the shape the gate consumes.</summary>
    /// <param name="storedValue">The stored budget value: a JSON element from a deserialized profile, or a CLR object from one built in code.</param>
    /// <returns>The parsed budget. Never null.</returns>
    /// <exception cref="InvalidOperationException">The value is malformed.</exception>
    private static BudgetPolicy ParseBudgetPolicy(object storedValue)
    {
        JsonElement root = storedValue is JsonElement element
            ? element
            : JsonSerializer.SerializeToElement(storedValue, SpondereJson.Options);

        if (root.ValueKind != JsonValueKind.Object)
            throw MalformedBudget("the value is not a JSON object.");

        BudgetChannel total = root.TryGetProperty("total", out JsonElement totalElement)
            ? ParseChannel(totalElement, "total")
            : NoBudget;

        IReadOnlyDictionary<string, BudgetChannel> tools = root.TryGetProperty("tools", out JsonElement toolsElement)
            ? ParseToolChannels(toolsElement)
            : new Dictionary<string, BudgetChannel>();

        return new BudgetPolicy(total, tools);
    }

    /// <summary>Parses the per-tool channels of a budget value.</summary>
    /// <param name="toolsElement">The budget value's tools property.</param>
    /// <returns>One channel per tool, keyed by tool name. Never null.</returns>
    /// <exception cref="InvalidOperationException">The property is not a JSON object, or a channel in it is malformed.</exception>
    private static IReadOnlyDictionary<string, BudgetChannel> ParseToolChannels(JsonElement toolsElement)
    {
        if (toolsElement.ValueKind != JsonValueKind.Object)
            throw MalformedBudget("'tools' is not a JSON object.");

        Dictionary<string, BudgetChannel> channels = new(StringComparer.Ordinal);

        foreach (JsonProperty property in toolsElement.EnumerateObject())
            channels[property.Name] = ParseChannel(property.Value, $"tool '{property.Name}'");

        return channels;
    }

    /// <summary>Parses one budget channel.</summary>
    /// <remarks>
    /// A channel with no limit holds no budget, so it parses as an allow channel whatever rule it names. A channel
    /// with a limit must name a rule, and that rule must not be allow.
    /// </remarks>
    /// <param name="channelElement">The channel's JSON value.</param>
    /// <param name="channelName">Name the channel is reported under in a malformed-value message.</param>
    /// <returns>The parsed channel. Never null.</returns>
    /// <exception cref="InvalidOperationException">The channel is malformed.</exception>
    private static BudgetChannel ParseChannel(JsonElement channelElement, string channelName)
    {
        if (channelElement.ValueKind != JsonValueKind.Object)
            throw MalformedBudget($"channel '{channelName}' is not a JSON object.");

        BudgetRule? rule = ReadRule(channelElement, channelName);
        int? limit = ReadLimit(channelElement, channelName);

        if (limit is null)
            return NoBudget;

        if (rule is null)
            throw MalformedBudget($"channel '{channelName}' carries a limit and no rule.");

        if (rule == BudgetRule.Allow)
            throw MalformedBudget($"channel '{channelName}' names the allow rule and carries a limit.");

        return new BudgetChannel(limit, rule.Value);
    }

    /// <summary>Reads a channel's rule.</summary>
    /// <param name="channelElement">The channel's JSON value.</param>
    /// <param name="channelName">Name the channel is reported under in a malformed-value message.</param>
    /// <returns>The rule, or null when the channel names none.</returns>
    /// <exception cref="InvalidOperationException">The rule is not a string, or it names an unknown rule.</exception>
    private static BudgetRule? ReadRule(JsonElement channelElement, string channelName)
    {
        if (!channelElement.TryGetProperty("rule", out JsonElement ruleElement)
            || ruleElement.ValueKind == JsonValueKind.Null)
            return null;

        if (ruleElement.ValueKind != JsonValueKind.String)
            throw MalformedBudget($"channel '{channelName}' carries a rule that is not a string.");

        return ParseRule(ruleElement.GetString()!, channelName);
    }

    /// <summary>Parses a rule name, ignoring case.</summary>
    /// <param name="ruleName">The rule name as stored.</param>
    /// <param name="channelName">Name the channel is reported under in a malformed-value message.</param>
    /// <returns>The rule.</returns>
    /// <exception cref="InvalidOperationException">The name is not a known rule.</exception>
    private static BudgetRule ParseRule(string ruleName, string channelName) => ruleName.ToLowerInvariant() switch
    {
        "allow" => BudgetRule.Allow,
        "deny" => BudgetRule.Deny,
        "hitl" => BudgetRule.Hitl,
        "endrun" => BudgetRule.EndRun,
        _ => throw MalformedBudget($"channel '{channelName}' names an unknown rule '{ruleName}'."),
    };

    /// <summary>Reads a channel's limit.</summary>
    /// <param name="channelElement">The channel's JSON value.</param>
    /// <param name="channelName">Name the channel is reported under in a malformed-value message.</param>
    /// <returns>The limit, or null when the channel sets none.</returns>
    /// <exception cref="InvalidOperationException">The limit is not an integer.</exception>
    private static int? ReadLimit(JsonElement channelElement, string channelName)
    {
        if (!channelElement.TryGetProperty("limit", out JsonElement limitElement)
            || limitElement.ValueKind == JsonValueKind.Null)
            return null;

        if (limitElement.ValueKind != JsonValueKind.Number || !limitElement.TryGetInt32(out int limit))
            throw MalformedBudget($"channel '{channelName}' carries a limit that is not an integer.");

        return limit;
    }

    /// <summary>Builds the error for a budget value the gate cannot enforce.</summary>
    /// <param name="detail">What is wrong with the value.</param>
    /// <returns>The error to throw. Never null.</returns>
    private static InvalidOperationException MalformedBudget(string detail) =>
        new($"The stream's budget config is malformed: {detail}");
}
