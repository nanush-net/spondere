# Writing archetype and instance JSON files

This page opens the Authoring section, which is about the file-writing way
of building graphs: naming the JSON directly, in a text editor or through an
AI assistant, outside the visual editor. Spondere reads these files
directly, so a correct pair works without ever opening the interface. The
other way - composing the graph visually in the editor while an assistant
works on the stored files beside you - is covered in
[Authoring with an AI assistant](authoring-with-ai).

The two files are small:

- An **archetype** is a graph definition: which nodes, how they connect, which
  projections the graph uses, and which inputs the graph author chose to make
  configurable.
- An **instance** points at an archetype and carries the values for its
  configurable inputs: which model to use, which system prompt, which
  parameters.

The pages in this section cover the work in order:

| Page | What it gives you |
| --- | --- |
| [Archetype file format](archetype-format) | Every field of the archetype file, and which fields a hand-written file may leave empty |
| [Instance file format](instance-format) | The instance and profile format, and how a profile value is written |
| [Node catalog](nodes) | Every node type this build registers: ports, value fields, defaults |
| [Type catalog](types) | Every graph type: its value shape, whether it can be embedded, whether it resolves through a pool |
| [Graph rules](graph-rules) | What makes a graph valid: edges, activation flow, bindings, loops, variables |
| [Config rules](config-rules) | Where a value lives: on the graph, in the profile, or in a pool, and how the chain resolves it |
| [Authoring with an AI assistant](authoring-with-ai) | The two working patterns: the agent writes files itself, or collaborates in the editor |
| [Validating what you wrote](validating) | The validation API: how to check a file, and how to read the answer |
| [Worked example: a chat pair](examples/chat-example) | A complete archetype and instance, annotated field by field |

A typical session looks like this: read the two format pages and the catalogs,
write the pair, validate it through the API, fix what the validator reports,
repeat until both files pass, then import them into Spondere. The
[worked example](examples/chat-example) shows the whole cycle on one pair.

The format pages are facts. The rule pages are decisions: they explain the
validator's error messages, which name the rule that was broken, so when a
validation run fails you can look the check up there.
