# Archetype file format

An archetype file is JSON in Spondere's storage format: snake-case field
names throughout. This page covers every field, what it means, and which
fields a hand-written file may leave empty.

An archetype file in this format is what the app's Import accepts, and what
Export produces. Import never accepts any other arrangement of fields. A file
that parses as this format is imported even when validation finds issues; the
issues are shown after import and can be fixed in the editor. A file that
does not parse as this format is rejected and nothing is created. Note that
Export writes the stored archetype: unsaved changes in the editor are not in
the file.

The validation API accepts exactly this format too. Fields validation does not
read may be filled with neutral values or omitted as described below.

## The whole file

```json
{
  "id": "a17a3ce82b1f4d9d9c0a55f0e1b2c3d4",
  "name": "Chat Example",
  "graph": {
    "nodes": [],
    "edges": [],
    "variables": [],
    "graph_hash": ""
  },
  "layout": {
    "sections": []
  },
  "projections": ["chat", "events"],
  "control_trigger_bindings": {
    "bindings": []
  },
  "validation_hash": ""
}
```

## Top-level fields

| Field | Type | Meaning | May omit? |
| --- | --- | --- | --- |
| `id` | string | The store-assigned entity id. In a hand-written file any unique string works; the store assigns its own id at import. | No - give it any unique value |
| `name` | string | Display name. Optional: null or absent when unnamed. | Yes |
| `graph` | object | The graph topology. Required - a body without one is rejected as not a complete archetype. | No |
| `layout` | object | The authored organization of the config page. Empty sections is fine. | No - use an empty object |
| `projections` | array | Projection ids the archetype declares, such as `chat` or `events`. Omit or leave empty to declare none. | Yes |
| `control_trigger_bindings` | object | Bindings from projection input controls to trigger nodes. | Yes |
| `validation_hash` | string | Filled by the system when the archetype is saved through the editor. Leave empty in hand-written files. | Yes |

## The graph object

| Field | Type | Meaning |
| --- | --- | --- |
| `nodes` | array | The placed nodes, in any order. |
| `edges` | array | The connections between node ports. |
| `variables` | array | Variable declarations the graph's variable nodes reference by id. |
| `graph_hash` | string | Computed by the system from the graph. Hand-written files leave it empty; validation recomputes it fresh and reports it in its response. |

## The node object

```json
{
  "node_id": "0f1e6c22-5d7a-4b9e-8c1d-2a3f4b5c6d71",
  "node_type": "RequestBuilderNode",
  "display_name": null,
  "x": 560,
  "y": 350,
  "config": {
    "surfaced_inputs": ["parameters"],
    "values": {}
  }
}
```

| Field | Type | Meaning | May omit? |
| --- | --- | --- | --- |
| `node_id` | string | Unique within the graph. UUID shape is the convention, not a rule. | No |
| `node_type` | string | The node type name, exactly as in the [node catalog](nodes). Example: `RequestBuilderNode`. | No |
| `display_name` | string | Canvas label. Null uses the node type as its label. | Yes |
| `x`, `y` | number | Canvas position. Not validated; any numbers work. | Yes in hand-written files |
| `config` | object | The graph author's config choices for this node, or null. | Yes |

The `config` object carries two lists:

- `surfaced_inputs` - input names the author chose to surface, so instances
  may set values for them. See [Config rules](config-rules) for when this
  matters.
- `values` - values the author set on the node itself, keyed by input name.
  A value on an input that is *not* surfaced is a **fixed value**: instances
  cannot override it. A value on a surfaced input is a **graph default**.

## The edge object

```json
{
  "source_node_id": "6767f542-daae-4bc1-8ea4-5c9664e6f94c",
  "source_port": "string",
  "target_node_id": "17a2b8e4-6c3f-4d8a-9e2b-3c4d5e6f7a82",
  "target_port": "activation",
  "waypoints": []
}
```

| Field | Type | Meaning |
| --- | --- | --- |
| `source_node_id`, `source_port` | string | The output port the edge starts at. |
| `target_node_id`, `target_port` | string | The input port the edge ends at. |
| `waypoints` | array | Canvas routing points. Hand-written files leave it empty. |

An edge's port types must match. See [Graph rules](graph-rules).

## The variable declaration object

```json
{
  "variable_id": "f3a1c9d8-7e42-4a6b-9c15-2d8e4f6a0b31",
  "name": "last_topic",
  "type_name": "StringValue"
}
```

| Field | Type | Meaning |
| --- | --- | --- |
| `variable_id` | string | Stable identity the variable nodes reference. Unique within the graph. |
| `name` | string | Display name and the name recorded on the stream. |
| `type_name` | string | The graph type the variable holds, such as `StringValue`. |

A variable is graph structure: it is declared once here and referenced by id
from `WriteStringVariable`-style nodes. See [variables](graph-rules#variables)
in Graph rules.

## What the validation API computes for you

Three fields carry system-computed values: `graph.graph_hash`,
`validation_hash`, and the canvas positions. Leave the hashes empty and the
positions at anything sensible; validation computes the hashes fresh and
reports them, and the store writes its own at save time.
