# Instance file format

An instance points at an archetype and carries the values for that
archetype's configurable inputs. The values live in the instance's
**profile**. This page covers the file and the profile entry shapes.

## The whole file

```json
{
  "id": "b26b4d2c9c304e8e8e2d66f0f2c3d4e5",
  "name": "Chat Example",
  "archetype_ref": "a17a3ce82b1f4d9d9c0a55f0e1b2c3d4",
  "profile": {
    "values": {}
  },
  "is_public": false,
  "description": "Chat Example",
  "category": null,
  "tags": []
}
```

## Top-level fields

| Field | Type | Meaning | May omit? |
| --- | --- | --- | --- |
| `id` | string | The store-assigned entity id. Any unique string in a hand-written file. | No - give it any unique value |
| `name` | string | Display name. | Yes |
| `archetype_ref` | string | The id of the archetype the instance is built from. Must name an archetype in the entity store, unless you validate as an inline bundle (see [Validating](validating)). | Yes when bundled |
| `profile` | object | The config values. Omitted profile means an empty one. | Yes |
| `is_public` | boolean | Catalog visibility. | Yes |
| `description` | string | Author-set description. | Yes |
| `category` | string | Author-set category. | Yes |
| `tags` | array | Author-set tags. | Yes |

## The profile

A profile maps **config keys** to **config entries**. The key format is the
node id and the input name joined by a dot:

```
<node-id>.<input-name>
```

For example, for a node whose id is `d4571ec3-3d41-45a0-bbbd-de9208320a7f`
and whose surfaced input is `model`:

```
d4571ec3-3d41-45a0-bbbd-de9208320a7f.model
```

Which inputs a graph exposes, and what keys exist to write, is told by
validation: its response carries the **config surface**, the list of keys a
profile may set. Write your archetype first, validate it, and read the keys
off the surface. See [Validating](validating).

## The config entry

Every value is an object with a `source` and a `value`:

```json
"d4571ec3-3d41-45a0-bbbd-de9208320a7f.model": {
  "source": "Pool",
  "value": {
    "pool_entry_id": "server/ds410"
  }
}
```

```json
"d4571ec3-3d41-45a0-bbbd-de9208320a7f.system_prompt": {
  "source": "Embedded",
  "value": {
    "text": "## Identity:\nYou are a friendly assistant."
  }
}
```

| Field | Meaning |
| --- | --- |
| `source` | `Embedded` for a direct value, or `Pool` for a reference into a pool. |
| `value` | The value itself. Its shape depends on the input's type - see the [type catalog](types). |

**Embedded** - the value is written directly in the profile. The `value`
object's shape is the type's value shape: `{"text": "..."}` for a system
prompt, `{"temperature": 1, "max_tokens": 5000}` for inference parameters.

**Pool** - the value is a reference. A pool reference is a qualified id:
`server/<entry-id>` for a server-scope pool or `client/<entry-id>` for one on
this device. The reference is validated against the real pool entries at
validation time, so a stale id reports as a validation issue naming the key.

Whether a type accepts an embedded value, a pool reference, or both is in
the [type catalog](types). A type that only resolves through a pool has no
embedded shape - a model is always a pool reference, for example.

## Profile keys that fail validation

Two profile mistakes the validator reports by check name:

- `unknown-config-key` - the key matches no input on the graph. The graph
  changed under the profile, or the key is typed wrong (wrong node id, wrong
  input name).
- `fixed-input-key` - the key names an input the graph author set a fixed
  value for. The profile key can never take effect; remove it or surface the
  input on the graph (see [Config rules](config-rules)).

## A pool reference should name a real entry

The reference carries intent, not the value: its id is checked against the
pools this machine holds. Write `server/ds410` only when the server models
pool actually holds an entry `ds410`. When it does not, validation reports:

> `'server/ds410' is not in the server pool. Add the entry, or pick another.`

That is a correct, passing-shaped answer telling you the reference is stale -
not a file format problem. Ask which entries exist on the machine, pick one,
and update the value.
