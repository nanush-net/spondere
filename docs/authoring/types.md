# Type catalog

Every graph type this build registers, with its JSON value shape and how
config treats it. A port or value field carries its type by wire name, which
is the type name written here.

The three config questions a type answers:

- **Embedded** - can a profile carry the value directly? The `value` object
  in a profile entry then uses the shape in this table.
- **Pool** - does the value resolve through a pool? A pool-only input
  always surfaces, and its profile value is always a reference. A type that
  is both pool and embedded is the graph author's choice: surface it for the
  profile, or leave it unsurfaced and pin a fixed embedded value on the graph.
- **Surfaces by default?** - whether an unconnected input of this type
  appears in the config surface on its own, or only when the graph author
  flags it. This matters to instance authors: it decides which keys exist to
  write. See [Config rules](config-rules) for the full rule.

| Type | Embedded | Value shape | Pool | Surfaces by default? |
| --- | --- | --- | --- | --- |
| `ModelRef` | no | `{"pool_entry_id": "server/<id>"}` | yes | always |
| `EndpointRef` | no | `{"pool_entry_id": "..."}` | yes | always |
| `ProviderRef` | no | `{"pool_entry_id": "..."}` | yes | always |
| `SystemPrompt` | yes | `{"text": "..."}` | yes | author's choice |
| `StringValue` | yes | `{"text": "..."}` | yes | author's choice |
| `TriggerRef` | no | `{"pool_entry_id": "..."}` | yes | always |
| `InferenceParameters` | yes | `{"temperature": 1, "max_tokens": 5000}` - both fields optional | no | author's choice |
| `BoolFlag` | yes | `{"value": true}` | no | author's choice |
| `IntValue` | yes | `{"value": 5}` | no | author's choice |
| `VariableName` | graph only | `{"variable_id": "...", "text": "..."}` set on the graph | no | never in a profile |
| `LlmContext` | no | runtime payload | no | no |
| `LlmInferenceRequest` | no | runtime payload | no | no |
| `LlmInferenceResponse` | no | runtime payload | no | no |
| `UserMessage` | no | runtime payload | no | no |
| `Payload` | no | runtime payload | no | no |
| `ActivationSignal` | no | activation only | no | no |

Read the table with the catalog in mind: the pool-only rows (`ModelRef`,
`EndpointRef`, `ProviderRef`, `TriggerRef`) are always config keys, the
author's-choice rows appear as keys when the graph author flagged them, and
the runtime rows never surface at all.

One special case: the profile entry for a pool-typed input that also
carries an embedded shape (SystemPrompt, StringValue) can pick either
source. A model is always a reference; a prompt is either written directly
or picked from a prompt pool.

## Notes on the payload types

- `ActivationSignal` is the reserved type for activation-only ports. An
  input activation port accepts any concrete type; an output activation
  port connects only to another activation port.
- `Payload` carries a trigger's raw payload; a parser node interprets it.
  No parser nodes are registered yet in this build.
- `VariableName` is a variable node's reference to a graph variable
  declaration - the graph's own structure, set on the graph, never in a
  profile.
