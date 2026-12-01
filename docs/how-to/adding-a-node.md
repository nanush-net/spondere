# Adding a node

A node is a unit of work the engine runs as one step of a graph. This page
covers the contract, the declaration pieces, and the execution shape. It is
for people who build nodes into Spondere itself. If you are writing a profile
that uses nodes, read [Node catalog](../authoring/nodes) instead - that page
lists what ships; this page shows how to build one.

The worked examples live in [Nodes Examples](node-walkthroughs).

## The contract

`INode` has three members:

```csharp
public interface INode
{
    NodeDescriptor Descriptor { get; }
    NodeDefaults? Defaults { get; }
    Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken);
}
```

One instance of a node is created per node type at registration and reused for
every run. Keep no per-run state in fields. Everything the node needs for one
execution comes through the `INodeContext` argument.

Three rules govern `ExecuteAsync`:

- A result with `Status == NodeStatus.Failed` is a normal outcome. The engine
  records the failure and delivers no outputs.
- An exception that is not cancellation is not caught by the engine.
- `OperationCanceledException` is the one expected exception. The engine
  records the node as aborted.

`INodeContext` is the only handle a node has to the engine: inputs, value
fields, the trigger payload, the loop context, the event emitter, and the
capabilities granted to the run. A node resolves no service of its own.

## Ports and value fields

A port is a typed handle declared as a static field. The CLR type parameter is
the single source of truth for the wire type name; there is no type name
string to keep in sync. The engine, the validator, and the client read the
`PortDescriptor` produced by `ToDescriptor()`.

`InputPort<T>` members:

| Member | Type | What it means |
| --- | --- | --- |
| `Name` | `string` | Port name. Matched against the target port name of a graph edge. |
| `Required` | `bool` | Default `true`. A required port with no value and no default fails the read. |
| `Convergence` | `ConvergenceSemantics` | `And` (default): the node starts once every connected source delivered. `Or`: the node starts on the first delivery. |
| `PersistAcrossRuns` | `bool` | Default `false`. When true, the buffered value survives a completed run. |
| `Tooltip` | `string` | One sentence describing the value, shown on hover in the canvas. |

`OutputPort<T>` carries `Name` and `Tooltip`. Both port types expose
`TypeName` (derived from `T`) and `ToDescriptor()`.

A value field is a typed setting on the node that travels through the config
pipeline, not through an edge. Use a value field for a fixed setting the
instance author configures once - a constant, a mode, a named reference. Use
an input port for a value another node produces. A value field is always
required in effect: it always carries a default, and the config chain resolves
it before the node runs.

`ValueField<T>` members:

| Member | Type | What it means |
| --- | --- | --- |
| `Name` | `string` | Field name. Keyed as `<node-id>.<field-name>` in the config surface. |
| `Default` | `T` | The value used when config sets nothing. Always present. |

### Two default mechanisms

Two distinct defaults exist. Do not merge them.

- `ValueField<T>.Default` is the value field's own default. It always exists.
  It applies to value fields only.
- `NodeDefaults` (via `NodeDefaults.Create().SetDefault(port, value).Build()`)
  is a separate, optional set of defaults for **input ports**. The input
  reader applies it when a port has no delivered value. A node with no
  defaulted input ports returns null from `Defaults`.

```csharp
public NodeDefaults? Defaults { get; } = NodeDefaults.Create()
    .SetDefault(IncludeThinking, new BoolFlag { Value = true })
    .Build();
```

A connected input overrides the default. A default is not a hidden value; it is
node data, visible on the descriptor surface.

## The descriptor

`NodeDescriptor` is a positional record. It is declaration data: the engine,
the validator, the config pass, and the client all read it.

| Member | Type | What it means |
| --- | --- | --- |
| `NodeVersion` | `int` | The node type's version. |
| `Category` | `string` | The palette category the node is grouped under. |
| `Description` | `string` | The node's display description. |
| `InputPorts` | `IReadOnlyList<PortDescriptor>` | The input port descriptors, from `ToDescriptor()`. |
| `OutputPorts` | `IReadOnlyList<PortDescriptor>` | The output port descriptors. |
| `Capabilities` | `IReadOnlyList<Type>?` | The capabilities the node requires. Runtime metadata; not serialized. |
| `IsTrigger` | `bool` | Whether the node is a trigger. Default false. |
| `ValueFields` | `IReadOnlyList<ValueFieldDescriptor>?` | The value field descriptors. Null when the node declares none. |
| `EmittedEvents` | `IReadOnlyList<NodeEventDescriptor>?` | The events the node declares on its event surface. Null when it declares none. |

## Reading inputs

Read inputs with `ReadInputs`, an extension on `INode`. It returns an
`InputReader` bound to the context and the node's `Defaults`. Chain one call
per port, then check `Fail`:

```csharp
var reader = this.ReadInputs(context)
    .GetFirst(InferenceResult, out InferenceResult inferenceResult);

if (reader.Fail is { } fail)
    return fail;
```

`GetFirst<T>` reads one value. `GetAll<T>` reads every value delivered to a
multi-input port, in delivery order. Resolution order for both: the delivered
value, then the node's `Defaults`, then - for a required port - a recorded
failure. The reader accumulates every failure instead of stopping at the
first, so one pass reports every missing input. `Fail` is null when nothing
failed; otherwise it is a ready-made failed `NodeResult` whose reason joins
every recorded message.

Pass a `failMessage` to override the derived message for one port.

## Writing outputs

Set outputs with `NodeResult.SetOutputPort(port, value)`, chain further
`.Set(...)` calls on the returned builder, and finish with `.Complete()`:

```csharp
return NodeResult.SetOutputPort(Text, text).Complete();
```

Setting the same port twice keeps the last value. For an expected failure - a
missing capability, a bad input the node can name - return
`NodeResult.Fail(reason)`. Do not throw for expected failures; the engine does
not catch them. Reserve exceptions for cancellation.

## Capabilities

A capability is an interface the run grants to the node. Declare the ones the
node needs on the descriptor, then resolve them from the context:

```csharp
Capabilities: Capability.Use<IRunControl, IToolExecution>()
```

```csharp
IRunControl? runControl = context.GetCapability<IRunControl>();
if (runControl == null) return NodeResult.Fail("Could not get the `Run Control` capability");
```

A capability the run does not grant resolves to null. Treat null as a hard
failure with a message that names the capability. Declare exactly what the node
uses - the declaration is what the run grants.

## Events

The context carries an event emitter on every run. Emit through it:

```csharp
await context.EventEmitter.EmitAsync(
    SemanticEventTypes.ToolCallCompleted,
    new Dictionary<string, object?>
    {
        [EventDataFields.ToolCallId] = toolCallRequest.Id,
        [EventDataFields.ToolName] = toolCallRequest.Name
    },
    contentRef,
    contentBytes,
    cancellationToken);
```

Content goes through a content reference, not inline payloads. Compute the
reference and the bytes together with `NodeUtils.GetContentBytesAndRef(content)`
and pass both. The emitter stores the content and appends the event; the event
carries the reference.

Declare the events the node emits on the descriptor's `EmittedEvents`, using
`SemanticEventTypes.Describe(...)` so the name and the description have one
source. The declaration is the author's statement to consumers; the engine does
not enforce it.

## Registration

Register the node at the composition root, in
`src/Spondere.Client/ClientServiceCollectionExtensions.cs`, inside the
`NodeRegistry` singleton:

```csharp
nodeRegistry.Register(new StringConstant());
```

The node type name is its CLR type name. There is no attribute, no scanning,
and no manifest. Registering a type name that is already registered throws at
startup. A node that is not registered does not exist as far as the engine is
concerned.

## Checklist for a new node

1. Add a `sealed class` in `src/Spondere.Nodes/` implementing `INode`.
2. Declare ports and value fields as static readonly fields with tooltips.
3. Build the descriptor: category, description, ports, value fields,
   capabilities, emitted events.
4. Return `null` from `Defaults` unless an input port has a default; if it
   does, use `NodeDefaults.Create()`.
5. Read inputs with `ReadInputs` and check `reader.Fail` before doing work.
6. Resolve every declared capability; fail with a named message when one is
   missing.
7. Return `NodeResult.SetOutputPort(...).Complete()`, or `NodeResult.Fail(...)`
   for expected failures. Do not throw.
8. Register the node in `ClientServiceCollectionExtensions.cs`.
9. If instance authors need to know the node exists, add it to the catalog in
   `Docs/authoring/nodes.md`.

## What this page does not cover

Triggers (`IsTrigger`, trigger payloads) and loop nodes (`LoopContext`, loop
entry and exit) follow the same contract but carry extra semantics. They are
out of scope here.

For a minimal example and a mid-size one, read
[Nodes Examples](node-walkthroughs). For the catalog instance authors read,
see [Node catalog](../authoring/nodes).
