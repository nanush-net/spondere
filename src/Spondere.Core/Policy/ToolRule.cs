using Spondere.Abstractions.Policy;

namespace Spondere.Core.Policy;

/// <summary>A policy rule for one tool.</summary>
/// <remarks>
/// The instance tool policy store holds one rule per tool. The instance rules form the base tool list.
/// Stream-level narrowing events on the tape narrow the base, and the strictest access across both wins.
/// </remarks>
public sealed record ToolRule(string ToolName, PolicyRuleType PolicyRule);
