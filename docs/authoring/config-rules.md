# Config rules

Where a value lives: on the graph, in the instance profile, in a pool, or
on the node type's own default. This page explains the chain and the author
choices that shape it.

## The four levels

A config-surfaced input resolves through four levels, top first. A level
that sets a value wins; a level that sets none falls through.

1. **Stream override** - per-stream values recorded on the stream, set in
   the editor while working. A hand-written file has no stream, so this
   level is empty in validation.
2. **Instance profile** - the values the instance carries. What the
   [instance format](instance-format) page covers.
3. **Graph value** - a value the graph author set on the node in `config`.
   On a surfaced input it is a default the profile may override; on an
   unsurfaced input it is a **fixed value** the profile can never override.
4. **Node default** - the value the node's code declares for optional
   inputs, such as the chat extractor's both-flags-true defaults.

Validation resolves the chain and reports every level in its response: the
surface carries each input's node default and graph default, and the
resolved config maps each key to the value the profile resolves to.

## When an input surfaces at all

An input appears in the config surface - and gets a key an instance may
write - under these rules:

- A **pool-only** input (`ModelRef`, `EndpointRef`, `ProviderRef`, `TriggerRef`) always
  surfaces when unconnected. A pool-only input is always configurable;
  surfacing is not optional.
- An **author-surfaced** input - any type carrying an embedded value that
  is not graph-only (`InferenceParameters`, `BoolFlag`, `IntValue`,
  `SystemPrompt`, `StringValue`) - surfaces when the graph author lists it
  in the node's `surfaced_inputs`, or when the author set a value on it
  (as a fixed value). Leaving one of these unsurfaced pins the value to
  the graph; that is how a pool-and-embedded input stays out of the
  instance config.
- A **graph-only** input (`VariableName`) never reaches a profile. Its
  value is set on the graph and stays there.

Two practical consequences:

- To let instances change a parameter set, list `parameters` in the node's
  `surfaced_inputs`. To pin a parameter forever, put the value in the
  node's `values` and leave it unsurfaced - it becomes a fixed value.
- A port connected by an edge never surfaces: the edge's value wins over
  any config value. This is why the shipped chat example connects `context`
  by edge and surfaces `model`, `system_prompt`, and `parameters` for the
  instance to fill.

An input that a **control trigger binding claims** (the trigger node a
projection input control fires) takes no profile value: the control fires
the node directly. Its surface input carries the claim so you can see why it
takes no value.

## What the profile may and may not set

With the surface in hand, the profile's keys are checked against it:

- A key that matches no surface input reports `unknown-config-key` - the
  input was removed from the graph, or the key is wrong.
- A key that names a **fixed** input reports `fixed-input-key` - the graph
  author pinned it, so the profile key can never take effect.
- A **required** input with no value at any level reports
  `missing-required-input` - nothing supplies it, so the run would starve.
- A pool-typed input whose profile entry selects the pool source, where no
  pool exists for that type, reports `no-pool-for-type`.

The value kinds themselves are checked at the graph level: see
[Graph rules](graph-rules#config-value-kinds).

## How resolution proves the chain

When config validation passes, resolution runs the same chain to the end
and reports **resolved config**: each key and the value the profile
actually resolves to. A pool reference resolves to its full pool entry - a
model reference carries the provider model id and the provider it dispatches
through, and an endpoint reference carries the adapter it names. That
resolved config is the proof the pair works; a passing validation
with resolved config in its response is the finish line of any authoring
session. See [Validating](validating).
