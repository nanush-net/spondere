using Spondere.Abstractions.Policy;

namespace Spondere.Abstractions.Tools;

/// <summary>A tool a node declares as provided by its graph presence.</summary>
/// <remarks>
/// A node that provides a tool tied to its own presence in the graph lists it in its descriptor. The runtime
/// collects the declarations at build time, and the tool list the model sees is the union of the policy-approved
/// user tools and the provided tools. The tool is looked up in the registry by <see cref="ToolName"/>; it appears
/// in the list only when the graph carries the providing node.
/// The tool policy gather computes provided tools from the graph: a provided tool with no stored rule takes
/// <see cref="DefaultRule"/>, and a provided tool whose <see cref="UserOverridable"/> is false always takes
/// <see cref="DefaultRule"/> regardless of any stored rule. Tools whose <see cref="UserOverridable"/> is false
/// are hidden from the policy surface.
/// </remarks>
/// <param name="ToolName">The tool's registered name.</param>
/// <param name="DefaultRule">The rule the node declares as the tool's rule unless the user overrides it.</param>
/// <param name="UserOverridable">Whether the user can change the rule in the policy surface.</param>
public sealed record NodeProvidedToolDeclaration(string ToolName, PolicyRuleType DefaultRule, bool UserOverridable);
