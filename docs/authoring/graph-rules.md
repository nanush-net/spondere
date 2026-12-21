# Graph rules

What makes a graph valid. The validation API reports every broken rule by
check name; this page explains each rule and how to fix a violation. The
checks run in this order: node registration, edges, control bindings,
variables, loops.

## Node registration

Every `node_type` must be registered on the machine that validates the
graph. A type not registered reports:

> `node-type-registered`

Register or install the node type, or fix the name - type names are exact,
including capitalization. Check the [node catalog](nodes) for the exact
spellings this build registers.

## Edges

Three checks run on every edge, in order:

1. **Both endpoints exist** (`edge-node-exists`) - the source and target
   node ids name nodes in the graph. An issue here usually means a copy
   error in a UUID, or stale ids after a refactor.
2. **Both ports exist** (`edge-port-exists`) - the port names exist on the
   named nodes, in the right direction. Port names are exact, including
   spaces: the loop entry's body port is `loop body`, not `loop_body`.
3. **Types match** (`edge-type-match`) - the source port's type matches the
   target port's type by name. One exception by design: an *input*
   activation port accepts any concrete type, while an *output* activation
   port connects only to another activation port.

## Config value kinds

`config-value-kind` reports a node config choice that contradicts its
input's type:

- A value set on an input whose type is neither embedded nor pooled - the
  value has nowhere to be read. Remove it; the input is supplied by its
  port or not at all.
- A surfacing choice on a pool-only input - pool-only inputs surface
  without being flagged. Remove the input from `surfaced_inputs`.
- A surfacing choice on a graph-only input (a variable node's `name` is the
  only one in this build) - a graph value never reaches a profile, so
  surfacing it promises an override that cannot happen.

See [Config rules](config-rules) for the positive form of these rules.

## Control trigger bindings

A control trigger binding wires a projection input control to a trigger
node, so a projection's UI can fire the graph. Four checks:

- `control-binding-control-id` - the control id must be declared by exactly
  one projection the archetype declares. Bind `message-input` only when the
  archetype also declares `chat`.
- `control-binding-node-exists` - the trigger node id must name a node in
  the graph, and that node must be a trigger (`StringTriggerNode` or
  `TriggerNode` in this build).
- `control-binding-payload-type` - the bound node must output the payload
  type the control produces. The chat's `message-input` control produces
  `StringValue`, which is why it binds to a `StringTriggerNode` and not to a
  `TriggerNode`.
- `control-binding-node-unique` - within one projection, two controls
  cannot bind the same node. The same node bound by two different
  projections is legal.

## Variables

Variables are declared once on the graph and referenced by id from variable
nodes:

- `variable-id-unique` - one id, one declaration.
- `variable-name-unique` - two variables of one type under one name read as
  one variable everywhere, so the duplicate is reported.
- `variable-reference` - every variable node's `name` value field must
  carry the `variable_id` of a declared variable. An empty reference or a
  dangling one reports here.
- `variable-writer` - a declared variable that is read by some node must
  have a writer. A declared variable nobody touches is not reported.

## Loops

A loop is a cycle in the graph built from `LoopEntry` and `LoopExit`. The
checks cover the cycle's shape:

- `loop-cycle` - the structure must be a proper loop block: entry outside
  or at the top, exit at the bottom, the back-edge closing from exit to
  entry.
- `loop-entry-source` - the loop entry's input must come from a pre-loop
  chain or the back-edge.
- `loop-exit-condition` - the exit's condition input must be fed.
- `loop-exit-pairing` - each loop block pairs one entry with one exit.
- `loop-input-starvation` - a node inside the loop block whose inputs all
  come from outside the block would run once and never again; the check
  reports it.

Build loops with the pieces the [node catalog](nodes) shows: entry takes
activation in, fires the body, reports `iteration`; the exit routes `loop`
(back to entry) or `continue` (out) on a `condition` from something like a
`BoolConstant` or a comparison, against an optional `max iterations`.

## Seeded source port sharing

A **seeded source** is a node the runtime starts at run start without
waiting for an edge: it takes no incoming edge, is not a trigger, and every
required input carries a value without one (a node default or a graph
value). Its delivery is sticky - the value it emits stays readable for the
whole run, including every pass of a loop.

`seeded-source-port-sharing` - because the delivery is sticky, an input port
fed by a seeded source and also by other edges is a defect: the node would
keep reading the first value it ever received instead of the current one.
Give the seeded source its own input port, or remove it from the shared
port.
