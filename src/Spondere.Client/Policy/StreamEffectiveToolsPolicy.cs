using Spondere.Abstractions.Policy;
using Spondere.Abstractions.Tools;
using Spondere.Core.Content;
using Spondere.Core.Policy;

namespace Spondere.Client.Policy;

/// <summary>The stream's tool policy view: descriptors, instance base, stream overrides, and the effective policy.</summary>
public sealed record StreamEffectiveToolsPolicy(
    IReadOnlyList<ToolDescriptor> Descriptors,
    IReadOnlyDictionary<string, PolicyRuleType> InstanceBase,
    IReadOnlyDictionary<string, PolicyRuleType?> StreamOverrides,
    IReadOnlyDictionary<string, PolicyRuleType> Effective);
