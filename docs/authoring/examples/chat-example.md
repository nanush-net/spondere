# Worked example: a chat pair

One complete pair, written by hand, validated, annotated. The archetype is a
four-node chat graph; the instance selects the model, the adapter endpoint, the prompt, and the
parameters. This is the exact pair used to exercise the [validation
API](../validating) end to end.

## The archetype

```json
{
  "id": "a17a3ce82b1f4d9d9c0a55f0e1b2c3d4",
  "name": "Vit Test Graph",
  "graph": {
    "nodes": [
      {
        "node_id": "0f1e6c22-5d7a-4b9e-8c1d-2a3f4b5c6d71",
        "node_type": "StringTriggerNode",
        "display_name": "Vit Entry Trigger",
        "x": 80,
        "y": 350,
        "config": null
      },
      {
        "node_id": "17a2b8e4-6c3f-4d8a-9e2b-3c4d5e6f7a82",
        "node_type": "ChatExtractorNode",
        "display_name": null,
        "x": 320,
        "y": 350,
        "config": null
      },
      {
        "node_id": "1b5c3f96-7d40-4e9b-a13f-4d5e6f708b93",
        "node_type": "RequestBuilderNode",
        "display_name": null,
        "x": 560,
        "y": 350,
        "config": {
          "surfaced_inputs": ["parameters"],
          "values": {}
        }
      },
      {
        "node_id": "2c6d4077-8e51-4fa0-b240-5e6f7081c904",
        "node_type": "LlmNode",
        "display_name": "Vit Model",
        "x": 800,
        "y": 350,
        "config": null
      }
    ],
    "edges": [
      {
        "source_node_id": "0f1e6c22-5d7a-4b9e-8c1d-2a3f4b5c6d71",
        "source_port": "string",
        "target_node_id": "17a2b8e4-6c3f-4d8a-9e2b-3c4d5e6f7a82",
        "target_port": "activation",
        "waypoints": []
      },
      {
        "source_node_id": "17a2b8e4-6c3f-4d8a-9e2b-3c4d5e6f7a82",
        "source_port": "context",
        "target_node_id": "1b5c3f96-7d40-4e9b-a13f-4d5e6f708b93",
        "target_port": "context",
        "waypoints": []
      },
      {
        "source_node_id": "1b5c3f96-7d40-4e9b-a13f-4d5e6f708b93",
        "source_port": "request",
        "target_node_id": "2c6d4077-8e51-4fa0-b240-5e6f7081c904",
        "target_port": "llm_inference_request",
        "waypoints": []
      }
    ],
    "variables": [],
    "graph_hash": ""
  },
  "layout": {
    "sections": []
  },
  "projections": ["chat", "events"],
  "control_trigger_bindings": {
    "bindings": [
      {
        "control_id": "message-input",
        "trigger_node_id": "0f1e6c22-5d7a-4b9e-8c1d-2a3f4b5c6d71"
      }
    ]
  },
  "validation_hash": ""
}
```

What each choice does:

- **`StringTriggerNode` as the entry.** Its `string` output carries the
  message text as a `StringValue`. The chat projection fires it: the
  binding below connects the projection's `message-input` control to this
  node, and the control's payload type (`StringValue`) matches this node's
  output.
- **The trigger's `binding` value field** is left untouched: the control
  binding claims the node, so instead of a trigger definition the node
  answers to the projection's message input. Its surface input carries the
  claim, which is why the instance sets nothing for it.
- **`ChatExtractorNode` with no config.** Optional inputs unconnected fall
  to their node defaults: thinking and tool calls included. The extraction
  reads the conversation from the stream and hands the context window
  forward by edge.
- **`RequestBuilderNode` with `surfaced_inputs: ["parameters"]`.**
  `context` arrives by edge, so it does not surface. `model` and `endpoint`
  are pool-only types, which surface on their own without a flag - the model
  names the provider to dispatch to, the endpoint names the adapter that
  serializes the request. `system_prompt` is pool-typed, which surfaces on
  its own as well. `parameters` is an author-surfaced type, so listing it is
  what creates the key instances may write.
- **`LlmNode` takes the composed request.** It carries no config inputs.
- **`projections: ["chat", "events"]`** declares the chat view and the raw
  event tape. Declaring `chat` is what makes the `message-input` binding
  legal - a control must be declared by a projection the archetype uses.
- **Hashes empty.** `graph_hash` and `validation_hash` are computed by the
  system; validation reports the fresh `graph_hash` in its response.

## The instance

```json
{
  "id": "b26b4d2c9c304e8e8e2d66f0f2c3d4e5",
  "name": "Vit Test Chat",
  "archetype_ref": "a17a3ce82b1f4d9d9c0a55f0e1b2c3d4",
  "profile": {
    "values": {
      "1b5c3f96-7d40-4e9b-a13f-4d5e6f708b93.model": {
        "source": "Pool",
        "value": { "pool_entry_id": "server/ds410" }
      },
      "1b5c3f96-7d40-4e9b-a13f-4d5e6f708b93.endpoint": {
        "source": "Pool",
        "value": { "pool_entry_id": "server/oai" }
      },
      "1b5c3f96-7d40-4e9b-a13f-4d5e6f708b93.system_prompt": {
        "source": "Embedded",
        "value": { "text": "## Identity:\nYou are a friendly assistant." }
      },
      "1b5c3f96-7d40-4e9b-a13f-4d5e6f708b93.parameters": {
        "source": "Embedded",
        "value": { "temperature": 1, "max_tokens": 5000 }
      }
    }
  },
  "is_public": false,
  "description": "Vit Test Chat",
  "category": null,
  "tags": []
}
```

What each choice does:

- **`archetype_ref`** names the archetype above. In the bare-instance
  validation form this must be an *imported* archetype; for a hand-written
  pair, validate in the bundle form instead.
- **Four profile keys, one per surfaced input**, keyed by the request
  builder's node id. This is the whole key-format rule:
  `<node-id>.<input-name>`.
- **The model as a `Pool` source.** `server/ds410` names an entry in the
  server models pool; the pool reference is validated against real entries,
  and a stale id is the classic failure here. The model entry names the
  provider it dispatches through. Use an id your machine actually holds.
- **The endpoint as a `Pool` source.** `server/oai` names an entry in the
  server endpoints pool; the entry names the adapter that serializes the
  request. The endpoint is bound per graph, not by the model - the same
  model can be served through different adapters.
- **The prompt and parameters as `Embedded` sources** - written directly,
  shapes from the [type catalog](../types): `{"text": ...}` and
  `{"temperature": ..., "max_tokens": ...}`.

## What validation said

The archetype passed with zero issues and a surface carrying five inputs:
the trigger's `binding` (carrying the control claim), and the request
builder's `model`, `endpoint`, `system_prompt`, `parameters`.

The bundle passed and returned resolved config:

```json
{
  "1b5c3f96-7d40-4e9b-a13f-4d5e6f708b93.model": {
    "pool_entry_id": "server/ds410",
    "provider_model_id": "deepseek-v4.1-flash:1017-cloud",
    "provider": {
      "pool_entry_id": "server/ollama",
      "base_url": "http://localhost:11434",
      "scope": "Server"
    }
  },
  "1b5c3f96-7d40-4e9b-a13f-4d5e6f708b93.endpoint": {
    "pool_entry_id": "server/oai",
    "adapter_key": "oai-v1-chat-completions",
    "scope": "Server"
  }
}
```

The model reference came back resolved with its provider attached, and the
endpoint with the adapter it names - the dispatch takes the adapter from the
endpoint, the base URL from the provider, and the credential from the
secret store under the provider entry's id. That is the proof the pool
references named real entries and the pair runs.

One deliberate mistake, to see the failure shape: pointing the model at
`server/ds41` when the pool holds `ds410` reports

> `'server/ds41' is not in the server pool. Add the entry, or pick another.`

`passed: false`, source `config`, check `pool-validation-failed`, key
`...model`. The file format was fine; the reference was stale. That is
everyday life with pool references - pick ids from the machine's
actual pools.
