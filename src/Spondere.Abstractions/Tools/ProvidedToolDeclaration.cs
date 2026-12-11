using Spondere.Abstractions.Policy;

namespace Spondere.Abstractions.Tools;

/// <summary>A tool a node declares as provided by its graph presence.</summary>
/// <remarks>
/// A node that provides a tool tied to its own presence in the graph lists it in its descriptor. The runtime
/// collects the declarations at build time, and the tool list the model sees is the union of the policy-approved
/// user tools and the provided tools. The tool is looked up in the registry by <see cref="ToolName"/>; it appears
/// in the list only when the graph carries the providing node.
/// Only <see cref="ToolName"/> is consumed today. <see cref="DefaultRule"/> and <see cref="UserOverridable"/>
/// are carried for the node-declared tool rules feature and are not yet implemented: policy still decides
/// tool access by category, and graph-category tools are excluded from the policy surface.
/// </remarks>
/// <param name="ToolName">The tool's registered name.</param>
/// <param name="DefaultRule">The rule the node declares as the tool's starting point. Not yet implemented.</param>
/// <param name="UserOverridable">Whether the user can change the rule. Not yet implemented.</param>
public sealed record ProvidedToolDeclaration(string ToolName, PolicyRuleType DefaultRule, bool UserOverridable);
