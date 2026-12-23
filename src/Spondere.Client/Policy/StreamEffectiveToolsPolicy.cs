using Spondere.Abstractions.Policy;
using Spondere.Abstractions.Tools;
using Spondere.Core.Content;
using Spondere.Core.Policy;

namespace Spondere.Client.Policy;

/// <summary>The stream's tool policy view: descriptors, instance base, stream overrides, effective policy, and editability.</summary>
/// <remarks>
/// <see cref="Effective"/> carries one entry per tool the instance does not deny.
/// <see cref="UserOverridable"/> is false for tools the graph provides with overrides disabled; true for every other registered tool.
/// </remarks>
public sealed record StreamEffectiveToolsPolicy(
    IReadOnlyList<ToolDescriptor> Descriptors,
    IReadOnlyDictionary<string, PolicyRuleType> InstanceBase,
    IReadOnlyDictionary<string, PolicyRuleType?> StreamOverrides,
    IReadOnlyDictionary<string, PolicyRuleType> Effective,
    IReadOnlyDictionary<string, bool> UserOverridable);
