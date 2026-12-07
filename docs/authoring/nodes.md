# Node catalog

Every node type this build registers, with its ports, value fields, and
defaults. A graph node names its type in `node_type` exactly as written here.

Implementing a node yourself? See [Adding a node](../how-to/adding-a-node).

The registered set on any machine is the registry it starts with. Nodes by
category:

- Triggers: [StringTriggerNode](#stringtriggernode), [TriggerNode](#triggernode)
- Spondere core: [ChatExtractorNode](#chatextractornode), [RequestBuilderNode](#requestbuildernode), [LlmNode](#llmnode)
- Loops: [LoopEntry](#loopentry), [LoopExit](#loopexit)
- Variables: [WriteStringVariable](#writestringvariable), [WriteIntVariable](#writeintvariable), [WriteBoolVariable](#writeboolvariable), [ReadStringVariable](#readstringvariable), [ReadIntVariable](#readintvariable), [ReadBoolVariable](#readboolvariable)
- Branching: [BoolConstant](#boolconstant)

Conventions used in this page:

- **Activation ports** carry `ActivationSignal` - a run-control signal, not
  data. An output activation port connects only to an input activation port.
- **Trigger** marks a node that can receive an external invocation (a
  control trigger binding or a trigger definition fire).
- **Required** ports gate the node: it will not run until a value arrives.
  Optional ports may stay unconnected.
- **Value field** - an input that is not a port but a named setting on the
  node, resolved through the config chain (see [Config rules](config-rules)).
  Its type determines the value's JSON shape.

## StringTriggerNode

Category Triggers. Trigger: yes.

A trigger that receives a string as its payload and outputs it as a
`StringValue`. This is the node a chat projection's message input control
fires.

| Ports | Direction | Type | Required |
| --- | --- | --- | --- |
| `string` | output | StringValue | - |

Value fields:

| Field | Type | Default |
| --- | --- | --- |
| `binding` | TriggerRef | empty reference |

## TriggerNode

Category Triggers. Trigger: yes.

A pure trigger shell: fires on invocation and emits an activation signal,
passing no payload. Parsing the payload is a parser node downstream's job.
The binding names the trigger definition the node answers to, selected per
instance through the config chain.

| Ports | Direction | Type | Required |
| --- | --- | --- | --- |
| `activation` | output | ActivationSignal | - |

Value fields:

| Field | Type | Default |
| --- | --- | --- |
| `binding` | TriggerRef | empty reference |

## ChatExtractorNode

Category Spondere.

Reads the Event Stream and produces the conversation's context window,
grouped into runs. Maps the conversation's user input, assistant responses,
and thinking into the context items the request builder composes. Reads the
Event Stream, so it requires the stream-access capability at run time.

| Ports | Direction | Type | Required |
| --- | --- | --- | --- |
| `activation` | input | ActivationSignal | yes |
| `include_thinking` | input | BoolFlag | no - defaults to true |
| `include_tool_calls` | input | BoolFlag | no - defaults to true |
| `context` | output | LlmContext | - |

The two flag ports are optional and carry node defaults, so an unconnected
extraction includes thinking and tool calls. The node exposes these as
config-surface inputs when the graph author flags them, or leaves them at
their defaults.

## RequestBuilderNode

Category Spondere.

Combines the context window with the model, system prompt, and sampling
parameters into a request the Llm node dispatches. Ports:

| Ports | Direction | Type | Required |
| --- | --- | --- | --- |
| `context` | input | LlmContext | yes |
| `model` | input | ModelRef | yes |
| `system_prompt` | input | SystemPrompt | yes |
| `parameters` | input | InferenceParameters | yes |
| `request` | output | LlmInferenceRequest | - |

When an input port is connected by an edge, its value comes down the edge
and the input does not surface in config. When it is not connected, it
surfaces in config: instances select the model by pool reference, write the
system prompt, and set parameters. The shipped chat example connects only
`context` and surfaces the other three. See [Config rules](config-rules).

## LlmNode

Category Spondere.

Dispatches an inference request and streams the response.

| Ports | Direction | Type | Required |
| --- | --- | --- | --- |
| `llm_inference_request` | input | LlmInferenceRequest | yes |
| `llm_inference_response` | output | LlmInferenceResponse | - |

No config inputs; the request arrives composed on its input port.

## LoopEntry

Category Loops.

Starts one pass of a loop body when activation arrives. The pre-loop chain
and the loop's back-edge both connect to its input port, which converges
under Or semantics: the node fires on whichever delivers.

| Ports | Direction | Type | Required |
| --- | --- | --- | --- |
| `input` | input | ActivationSignal | yes - Or convergence |
| `iteration` | output | IntValue | - |
| `loop body` | output | ActivationSignal | - |

Port names carry spaces exactly as shown: an edge targeting the body port
writes `"target_port": "loop body"`.

## LoopExit

Category Loops.

The loop's closing node. Routes each pass either back to the loop entry or
out to the continuation, on the pass's condition, and against the loop's
declared maximum.

| Ports | Direction | Type | Required |
| --- | --- | --- | --- |
| `condition` | input | BoolFlag | yes - Or convergence |
| `max iterations` | input | IntValue | no |
| `loop` | output | ActivationSignal | - |
| `continue` | output | ActivationSignal | - |

`max iterations` is optional: connected delivery wins, otherwise a
config-surfaced value, and unset means unbounded. A pass at or past the
maximum continues out of the loop even when the condition is true.

## WriteStringVariable

Category Variables.

Writes a named string variable. The write is the value's route to the
stream, and the activation output continues the chain.

| Ports | Direction | Type | Required |
| --- | --- | --- | --- |
| `value` | input | StringValue | yes - fires on value arrival |
| `activation` | output | ActivationSignal | - |

Value fields:

| Field | Type | Default |
| --- | --- | --- |
| `name` | VariableName | empty reference |

## WriteIntVariable

Category Variables. Same shape as `WriteStringVariable` with a `value`
input of type `IntValue`.

## WriteBoolVariable

Category Variables. Same shape as `WriteStringVariable` with a `value`
input of type `BoolFlag`.

## ReadStringVariable

Category Variables.

On activation, reads the latest write of the named string variable and emits
it. Reading a variable that has not been written fails the node at run time;
authoring-time validation reports the missing writer as `variable-writer`.

| Ports | Direction | Type | Required |
| --- | --- | --- | --- |
| `activation` | input | ActivationSignal | yes |
| `value` | output | StringValue | - |

Value fields:

| Field | Type | Default |
| --- | --- | --- |
| `name` | VariableName | empty reference |

## ReadIntVariable

Category Variables. Same shape as `ReadStringVariable` with a `value`
output of type `IntValue`.

## ReadBoolVariable

Category Variables. Same shape as `ReadStringVariable` with a `value`
output of type `BoolFlag`.

## BoolConstant

Category Spondere.

Emits a fixed boolean flag on activation. A constant true feeds a loop
exit's condition for a counted loop; a constant of either value forces a
branch one way. Emits `Spondere.BoolConstantEmitted` with `value` on every
emission.

| Ports | Direction | Type | Required |
| --- | --- | --- | --- |
| `activation` | input | ActivationSignal | yes |
| `bool` | output | BoolFlag | - |

Value fields:

| Field | Type | Default |
| --- | --- | --- |
| `value` | BoolFlag | `{"value": true}` |
