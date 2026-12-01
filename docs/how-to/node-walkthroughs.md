# Nodes Examples

Two nodes, read end to end. The first is the smallest node in the tree. The
second is a mid-size node that declares a capability and emits an event.
Read [Adding a node](adding-a-node) first if the contract is new to you.

## StringConstant - the minimal node

`src/Spondere.Nodes/StringConstant.cs`. Emits a fixed string on activation.
One value field, one output, no capabilities, no events.

```csharp
public sealed class StringConstant : INode
{
    /// <summary>The input port that activates the node.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        required: false, tooltip: "The activation that makes the node emit its constant");

    /// <summary>The value field carrying the constant.</summary>
    public static readonly ValueField<StringValue> Value = new("value", Default: new StringValue());

    /// <summary>The output port carrying the constant.</summary>
    public static readonly OutputPort<StringValue> Text = new("text",
        tooltip: "The fixed string the node's value field holds");

    public NodeDefaults? Defaults => null;

    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Spondere",
        Description: "Emits a fixed string on activation.",
        InputPorts: [Activation.ToDescriptor()],
        OutputPorts: [Text.ToDescriptor()],
        ValueFields: [Value.ToDescriptor()]);

    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        StringValue text = (StringValue)context.ValueFields[Value.Name];
        return Task.FromResult(NodeResult.SetOutputPort(Text, text).Complete());
    }
}
```

What to notice:

- **The constant lives in a value field, not in `Defaults`.** `Defaults` is
  null because the node has no input port that needs one. The value field
  carries its own default (`new StringValue()`), and the config chain resolves
  it before the node runs.
- **The activation port is not required.** The node can run whenever it is
  reached; `required: false` says an unconnected activation does not gate it.
- **The value field is read straight from the context**, not through
  `ReadInputs`. `ReadInputs` is for ports. Value fields arrive on
  `context.ValueFields`, keyed by field name.
- **Registration** is one line in
  `src/Spondere.Client/ClientServiceCollectionExtensions.cs`:

```csharp
nodeRegistry.Register(new StringConstant());
```

## ToolCallNode - the mid-size node

`src/Spondere.Nodes/ToolCallNode.cs`. Parses an inference result for tool
calls, dispatches each through a gate, emits an event per call, and reports
whether any call happened.

The descriptor declares one input, one output, one event, and two
capabilities:

```csharp
public NodeDescriptor Descriptor { get; } =
    new(
        NodeVersion: 1,
        Category: "Spondere",
        Description: "Tool calling node, parses and pass tool calls to the gate for execution",
        InputPorts: [InferenceResult.ToDescriptor()],
        OutputPorts: [HasToolCalls.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ToolCallCompleted)],
        Capabilities: Capability.Use<IRunControl, IToolExecution>()
    );
```

The execution method reads the input with `ReadInputs`, then resolves the two
capabilities. A missing capability is a named failure, not an exception:

```csharp
var reader = this.ReadInputs(context)
    .GetFirst(InferenceResult, out InferenceResult inferenceResult);

if (reader.Fail is { } fail)
    return fail;

IRunControl? runControl = context.GetCapability<IRunControl>();
if (runControl == null) return NodeResult.Fail("Could not get the `Run Control` capability");

IToolExecution? toolExecutionGate = context.GetCapability<IToolExecution>();
if (toolExecutionGate == null) return NodeResult.Fail("Could not get the `Tool Execution Gate` capability");
```

Each tool call goes to the gate, then the node emits an event carrying the
outcome. The content - the tool's result - goes through a content reference,
not inline in the event payload:

```csharp
ToolCallGateResult callResult =
    await toolExecutionGate.RequestToolCallAsync(gateRequest, context.EventEmitter, cancellationToken);

var (contentBytes, contentRef) = NodeUtils.GetContentBytesAndRef(callResult.ToolCallResult);

await context.EventEmitter.EmitAsync(
    SemanticEventTypes.ToolCallCompleted,
    new Dictionary<string, object?>
    {
        [EventDataFields.Outcome] = callResult.Outcome,
        [EventDataFields.ToolCallId] = toolCallRequest.Id,
        [EventDataFields.ToolName] = toolCallRequest.Name
    },
    contentRef,
    contentBytes,
    cancellationToken);
```

The event declares only metadata (outcome, call id, tool name). The result
body travels as the content reference. That keeps the stream small and lets a
consumer fetch the bytes only when it needs them.

One failure path is worth naming: when the gate reports `EndRun`, the node
sets `hasCalls = false` and calls `runControl.Stop(...)`. The node still
returns a completed result with `HasToolCalls = false`; the stop is a run
control action, not a failure.

Registration, next to the other nodes in
`src/Spondere.Client/ClientServiceCollectionExtensions.cs`:

```csharp
nodeRegistry.Register(new ToolCallNode());
```

## The full-featured pattern

`src/Spondere.Nodes/LlmNode.cs` is the reference for the full-featured case:
streaming tokens through a content-stream capability, emitting started and
completed events, and persisting partial content when a run aborts. It is not
walked through here; read it when you need streaming or partial-content
persistence.
