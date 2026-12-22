# Validating what you wrote

The client exposes a read-only validation API for authoring: it parses an
archetype or instance, runs the validators, and reports - it never imports,
writes, or runs anything. Served by the client process on its local address
(`http://localhost:9191` in the standard setup), with no sign-in required:
the local loopback is the boundary.

Validate after every write. The response tells you what is broken by check
name, and a passing response carries everything an author needs to bind an
instance to the archetype.

## The routes

| Route | Body / path | Use it for |
| --- | --- | --- |
| `POST /validation/archetype` | An archetype file (storage format) | A hand-written archetype, before any import |
| `GET /validation/archetype/{id}` | The id of an imported archetype | An archetype already in the entity store |
| `POST /validation/instance` | Two forms, below | A hand-written instance, with or without its archetype |
| `GET /validation/instance/{id}` | The id of an imported instance | An instance already in the store, validated against its archetype |

The two instance POST forms:

- **Bundle** - one JSON object with `instance` and `archetype` keys, when
  neither is imported and you are writing both by hand. The inline
  archetype wins over any `archetype_ref` the instance names.
- **Bare** - just the instance, when its `archetype_ref` names an archetype
  already in the entity store.

## Example: validating a hand-written pair

```bash
curl -s -X POST http://localhost:9191/validation/archetype \
  -H "Content-Type: application/json" \
  --data-binary @archetype.json
```

```bash
curl -s -X POST http://localhost:9191/validation/instance \
  -H "Content-Type: application/json" \
  --data-binary @bundle.json
```

The bundle file is the two files nested:

```json
{
  "instance": { "...": "the instance file's content" },
  "archetype": { "...": "the archetype file's content" }
}
```

## Reading the response

```json
{
  "passed": false,
  "issues": [
    {
      "source": "config",
      "check": "pool-validation-failed",
      "key": "d4571ec3-....model",
      "problem": "'server/ds41' is not in the server pool. Add the entry, or pick another.",
      "resolution": null
    }
  ],
  "graph_hash": "48ce6d26...",
  "back_edges": [],
  "config_surface": { "inputs": [ "..." ] },
  "resolved_config_values": null
}
```

`passed` - the verdict. Fix the issues and revalidate; iterate until it is
true.

`issues` - every defect, from the layer that raised it. `source` names the
layer, `check` names the rule broken, `key` names the element:

| Source | Layer | What broke |
| --- | --- | --- |
| `graph` | Structural graph validation | Node types, edges, types, bindings, variables, loops - checks named in [Graph rules](graph-rules) |
| `surface` | Config surface extraction | An input whose type is not registered; the surface carries the partial surface the issues allow |
| `config` | Config validation and resolution | Profile keys, missing values, stale pool references - rules in [Config rules](config-rules) |
| `reference` | Instance's archetype reference | The `archetype_ref` names no imported archetype - expected for a bare instance whose archetype is not imported yet |

`graph_hash` - the hash computed fresh from the graph. A non-empty hash
means the graph is structurally sound; empty means graph validation failed
and the surface was never produced.

`config_surface` - the list of inputs a profile may set: each carries its
`key` (write this into the profile), its type, its required-ness, the node
default, and the graph default. This is the answer to "which keys exist for
my instance".

`resolved_config_values` - present only on a full pass. Each key and the value
the profile resolves to: an embedded value comes back as written, a pool
reference comes back resolved to its full entry (a model reference carries
its provider model id and its provider; an endpoint reference carries the
adapter it names). This is the proof the pair works.

## The finish line

A validation session ends when the response carries `"passed": true` with
resolved config present. At that point the archetype is structurally sound
and configurable, the profile is complete, and every pool reference
resolves on this machine.

For an imported pair, the same loop runs with the GET routes - the standard
step in the [assisted authoring pattern](authoring-with-ai#assisted-work-the-human-drives-in-the-editor),
where the validator checks exactly what the editor holds.
