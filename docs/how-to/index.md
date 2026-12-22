# How to extend Spondere

This section is for people who change the engine. It covers adding a new
graph type, making that type resolve through a pool, and writing the
validator that resolves it. It is written for Spondere contributors, and it
is complete enough for an outside author building against the same contracts.

The pages in order:

| Page | What it gives you |
| --- | --- |
| [Adding a graph type](adding-a-graph-type) | The `IGraphType` contract, the embedded-value fields, and how registration works |
| [Adding a pool type](adding-a-pool-type) | `IPoolReference`, `PoolTypeDefinition<T>`, entry fields, and the resolution flow |
| [Type example](worked-example-model-ref) | One pool type read end to end, from record to registration |

The authoring section covers the other side of the same system: what an
instance author writes in a profile, and how a pool-typed value resolves at
run time. Read [Config rules](../authoring/config-rules) alongside this
section if you want the user-facing view of what you are building.

## Where the code lives

Paths in this section are relative to the repository root.

| What | Where |
| --- | --- |
| Type contracts | `src/Spondere.Abstractions/Types/` |
| Pool machinery | `src/Spondere.Abstractions/Types/Pool/` |
| Shipped type records | `src/Spondere.Abstractions/Types/Resources/` |
| Pool definitions shipped by the client | `src/Spondere.Client/PoolTypes/` |
| Pool definitions shipped by inference | `src/Spondere.Inference/` |
| Registration (composition root) | `src/Spondere.Client/ClientServiceCollectionExtensions.cs` |
| The registry | `src/Spondere.Client/Config/GraphTypeRegistry.cs` |

## The shape of the work

A graph type is a record plus a static metadata property. A pool type adds
two more pieces: an interface marker on the record, and a definition class
that tells the engine how an entry becomes a resolved value. Registration
is one line for the type and one line for the definition, both in the
composition root.

If you only need an embedded value in a profile - an integer, a flag, a
string - stop after [Adding a graph type](adding-a-graph-type). If the
value must be picked from a shared list maintained by the user - models,
providers, endpoints, prompts, triggers - continue to [Adding a pool type](adding-a-pool-type).
