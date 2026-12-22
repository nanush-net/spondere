using System.Text.Json;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Capabilities.ToolCalls;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Policy;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Tools;
using Spondere.Abstractions.Types.Resources;
using Spondere.Nodes.ContextWindow.Helpers;

namespace Spondere.Nodes.Tools;

/// <summary>Dispatches the supersede_context tool calls in an inference result through the gate.</summary>
/// <remarks>
/// Handles the supersede_context calls only; <see cref="ToolCallNode"/> skips them. For each tool call in the
/// inference result, the node builds a tool-call gate request and dispatches it through
/// <see cref="IToolExecution"/>; the gate evaluates the tool's effective rule and runs the tool. The node consumes the
/// returned content payloads, creates a content entry per payload, and emits one ToolCallCompleted event per tool
/// call. The directive is built from the edits on the tool calls' arguments, validated independently of the tool:
///
/// <list type="number">
/// <item>Mode must be "remove" or "replace".</item>
/// <item>A replace edit must carry a summary.</item>
/// <item>Targets must parse as a seq range.</item>
/// <item>Valid replace edits and returned content payloads correlate by order: the Nth payload is the Nth valid replace edit's replacement.</item>
/// <item>A replace edit with no payload left moves to errors with the reason "no content returned for replace edit".</item>
/// </list>
///
/// A call whose gate outcome is not success applies no edits and contributes no references for replacement
/// correlation. The failure persists on the tape as the call's ToolCallCompleted event; the directive does not
/// repeat it. The directive carries only errors arising from the edits themselves.
/// One directive is built from all supersede_context calls in the inference result. The directive's clean references
/// are the content references of every entry this node emitted, failed calls included, so the supersede node removes
/// this node's own tool-result events from the window; the walk's pair rule removes the matching tool-call requests
/// with them. The content that reaches the window is the replacement content; the process of managing the context
/// never enters it.
/// The node does not need the run-control capability: the compaction flow does not stop runs.
/// </remarks>
public sealed class SupersedeToolNode : INode
{
    /// <summary>The input port carrying the inference result whose supersede_context tool calls to dispatch.</summary>
    public static readonly InputPort<InferenceResult> InferenceResult = new("inference_result",
        tooltip: "The inference result providing the tool calls");

    /// <summary>The output port carrying the assembled directive.</summary>
    public static readonly OutputPort<SupersedeTargetingDirective> Directive = new("directive",
        tooltip: "The supersede directive built from the `supersede_context` tool calls");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, the tool-execution capability, the tool-call event on its surface, and the supersede_context tool the node provides. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Tools",
        Description: "Invokes the supersede_context tool calls and builds the supersede directive.",
        InputPorts: [InferenceResult.ToDescriptor()],
        OutputPorts: [Directive.ToDescriptor()],
        Capabilities: Capability.Use<IToolExecution>(),
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ToolCallCompleted)],
        ProvidedTools: [new NodeProvidedToolDeclaration(ToolNames.SupersedeContext, PolicyRuleType.Allow, UserOverridable: false)]);

    /// <summary>Dispatches the supersede_context tool calls and emits the directive.</summary>
    /// <param name="context">The node's execution context.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the directive, or a failed result when the inference result input is missing or the tool-execution capability is unavailable. With no supersede_context calls in the result, the directive is empty.</returns>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(InferenceResult, out InferenceResult inferenceResult);

        if (inputReader.Fail is { } fail)
            return fail;

        IToolExecution? toolExecution = context.GetCapability<IToolExecution>();
        if (toolExecution == null)
            return NodeResult.Fail("Could not get the `Tool Execution` capability");

        List<ToolCall> calls = inferenceResult.Parts
            .OfType<ToolCall>()
            .Where(call => call.Name == ToolNames.SupersedeContext)
            .ToList();

        List<string> emittedRefs = [];
        List<(ToolCall Call, List<string> ContentRefs)> dispatched = [];
        foreach (ToolCall call in calls)
        {
            ToolCallGateRequest gateRequest = new()
            {
                ToolName = call.Name,
                Arguments = call.Arguments,
                StreamId = context.StreamId
            };

            ToolCallGateResult callResult =
                await toolExecution.RequestToolCallAsync(gateRequest, context.EventEmitter, cancellationToken);

            List<ContentEntry> entries = ToolCallContent.ToContentEntries(callResult.ToolCallResult);
            List<string> callRefs = entries
                .Select(entry => entry.ContentInfo.ContentRef)
                .Where(contentRef => contentRef is not null)
                .Select(contentRef => contentRef!)
                .ToList();
            emittedRefs.AddRange(callRefs);

            await context.EventEmitter.EmitAsync(
                SemanticEventTypes.ToolCallCompleted,
                new Dictionary<string, object?>
                {
                    [EventDataFields.Outcome] = callResult.Outcome,
                    [EventDataFields.ToolCallId] = call.Id,
                    [EventDataFields.ToolName] = call.Name
                },
                entries.Count > 0 ? entries : null,
                cancellationToken);

            // A failed or held call's payload carries the failure reason, not replacement content, so it contributes no refs for replacement correlation.
            bool succeeded = callResult.Outcome == ToolCallOutcome.Succeeded;

            dispatched.Add((call, succeeded ? callRefs : []));
        }

        return NodeResult.SetOutputPort(Directive, BuildDirective(dispatched, emittedRefs)).Complete();
    }

    /// <summary>Builds the directive from the dispatched calls and the content references they produced.</summary>
    /// <remarks>
    /// The edits are read from each call's arguments and validated independently of the tool. Content references
    /// correlate to valid replace edits by order: the first unused reference of a call fills its first valid
    /// replace edit, and so on, across calls in dispatch order. A reference left unconsumed when its call's edits
    /// run out is dropped; references never move across calls. A replace edit whose targets do not parse still
    /// consumes its reference so the correlation stays aligned for the call's remaining edits.
    /// A call that did not succeed applies no edits and produces no directive error; the failure is on the tape as
    /// the call's ToolCallCompleted event.
    /// </remarks>
    /// <param name="dispatched">The dispatched calls and their content references, in dispatch order.</param>
    /// <param name="emittedRefs">The content references of every entry this node emitted, in emission order, including entries from failed calls.</param>
    /// <returns>The assembled directive. The clean list carries the deduplicated emitted references.</returns>
    private static SupersedeTargetingDirective BuildDirective(List<(ToolCall Call, List<string> ContentRefs)> dispatched, IReadOnlyList<string> emittedRefs)
    {
        List<SupersedeReplacement> replacements = [];
        List<string> removals = [];
        List<SupersedeError> errors = [];

        foreach ((ToolCall call, List<string> contentRefs) in dispatched)
        {
            if (!TryParseEdits(call.Arguments, out List<SupersedeEdit> edits, out SupersedeError? parseError))
            {
                errors.Add(parseError!);
                continue;
            }

            int refIndex = 0;
            foreach (SupersedeEdit edit in edits)
            {
                bool isReplace = string.Equals(edit.Mode, "replace", StringComparison.OrdinalIgnoreCase);
                bool isRemove = string.Equals(edit.Mode, "remove", StringComparison.OrdinalIgnoreCase);
                string targets = edit.Targets ?? string.Empty;
                bool targetsParse = TryParseTargets(targets);

                if (!isReplace && !isRemove)
                {
                    errors.Add(new SupersedeError(targets, "mode must be \"remove\" or \"replace\""));
                    continue;
                }

                if (isRemove)
                {
                    if (!targetsParse)
                    {
                        errors.Add(new SupersedeError(targets, "targets do not parse as a seq range"));
                        continue;
                    }

                    removals.Add(targets);
                    continue;
                }

                bool hasSummary = !string.IsNullOrWhiteSpace(edit.Summary);
                string? contentRef = null;
                if (hasSummary)
                {
                    // The tool emits one payload per replace edit with a summary, so a reference exists for this edit.
                    contentRef = refIndex < contentRefs.Count ? contentRefs[refIndex] : null;
                    refIndex++;
                }

                if (!hasSummary)
                {
                    errors.Add(new SupersedeError(targets, "replace edit requires a summary"));
                    continue;
                }

                if (!targetsParse)
                {
                    errors.Add(new SupersedeError(targets, "targets do not parse as a seq range"));
                    continue;
                }

                if (contentRef is null)
                {
                    errors.Add(new SupersedeError(targets, "no content returned for replace edit"));
                    continue;
                }

                replacements.Add(new SupersedeReplacement(targets, contentRef));
            }
        }

        return new SupersedeTargetingDirective
        {
            Replacements = replacements,
            Removals = removals,
            PartRemovals = [],
            CleanRefs = BuildCleanRefs(emittedRefs),
            Errors = errors
        };
    }

    /// <summary>Builds the directive's cleanup references from the references this node emitted.</summary>
    /// <remarks>The clean list carries every emitted reference, deduplicated, in emission order.</remarks>
    /// <param name="emittedRefs">The emitted references, in emission order.</param>
    /// <returns>The deduplicated references.</returns>
    private static List<string> BuildCleanRefs(IReadOnlyList<string> emittedRefs)
        => [.. emittedRefs.Distinct(StringComparer.Ordinal)];

    /// <summary>Parses the edits array from a tool call's arguments.</summary>
    /// <param name="argumentsJson">The tool call's arguments, or null when the call carries none.</param>
    /// <param name="edits">The parsed edits, or an empty list when the arguments do not parse.</param>
    /// <param name="error">The error to report when the arguments do not parse; otherwise null.</param>
    /// <returns>True when the edits array parses; otherwise false.</returns>
    private static bool TryParseEdits(string? argumentsJson, out List<SupersedeEdit> edits, out SupersedeError? error)
    {
        edits = [];
        error = null;

        if (string.IsNullOrWhiteSpace(argumentsJson))
        {
            error = new SupersedeError("(none)", "the supersede_context call carries no arguments");
            return false;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(argumentsJson);
        }
        catch (JsonException)
        {
            error = new SupersedeError("(unparseable)", "the supersede_context arguments do not parse as JSON");
            return false;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("edits", out JsonElement editsElement)
                || editsElement.ValueKind != JsonValueKind.Array)
            {
                error = new SupersedeError("(none)", "the supersede_context arguments carry no edits array");
                return false;
            }

            foreach (JsonElement element in editsElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    edits.Add(new SupersedeEdit(null, null, null));
                    continue;
                }

                edits.Add(new SupersedeEdit(
                    ReadString(element, "targets"),
                    ReadString(element, "mode"),
                    ReadString(element, "summary")));
            }
        }

        return true;
    }

    /// <summary>Reads a string property from a JSON object, or null when it is absent or not a string.</summary>
    private static string? ReadString(JsonElement element, string name)
        => element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>Checks whether a targets string parses as a compact seq range.</summary>
    private static bool TryParseTargets(string targets)
    {
        try
        {
            _ = SeqRange.Parse(targets).ToList();
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>One edit entry of a supersede_context call.</summary>
    private sealed record SupersedeEdit(string? Targets, string? Mode, string? Summary);
}
