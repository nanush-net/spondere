# What Spondere is

Spondere is an open-source platform for building, running, and managing AI
agents and automations. One tool covers the whole lifecycle, from authoring the
agent to operating it, instead of a stack of single-purpose tools wired
together.

An agent here is a graph, not a prompt with instructions taped on. Nodes do the
work, wires carry the data, and a configuration supplies the values the graph
needs. You can draw the graph in the editor or write it as data. the settings
UI is derived from the graph either way. Because the graph is the agent, you can
change what it does at the structural level, not just what it is told.

Two rules hold across every run. First, any action that touches a resource
passes through a deterministic gate checked against your policies, and anything
not allowed is refused before it reaches the tool. Second, every step the engine
takes is written to an event stream, so you can see exactly what happened and
every other part of the platform builds on that record.

## Three terms worth knowing now

**Archetype:**\
The graph itself, with the nodes, the wires between them, and the
declarations that say which inputs are configurable and which projections the
stream shows. An archetype is the definition, and it is shared: many instances
can be built from one.

**Instance:** \
An agent you can run. It is an archetype plus a configuration. The
archetype is the shape of the work, the configuration supplies the values the
graph needs, such as which model to call and what system prompt to use.

**Stream:** \
One conversation with an instance. An instance can have many streams,
and each one keeps its own history. Configuration belongs to the instance and
applies to all of its streams.

So the order runs archetype, then instance, then stream: one definition, many
configured copies of it, and many conversations with each copy.

## The graph engine walk model

The engine does not follow a fixed sequence of steps. A node runs when the data it
needs has arrived on its inputs, and not before. When a node finishes, it passes
its result along the wires to whatever it feeds, and any node whose inputs are now
complete becomes ready and runs.

So the order of work is decided by the data, not by a list written in advance. Two
nodes that are both ready run at the same time. A graph can ask one model to plan
and another to write, or repeat a step until a condition holds, and the engine
follows it without needing to be told the sequence.

## The configuration comes from the graph

Each node declares which of its inputs are configurable. The interface builds the
settings page from those declarations, so the fields you see are the ones the graph
actually accepts. There is no separate settings screen to keep in sync with the
graph, and nothing to update when the graph changes.

## Two kinds of data on every run

This is the idea worth understanding before anything else, because it explains most
of what you will see in the interface.

A run produces two different kinds of data, and Spondere keeps them apart.

### The event tape

Every step the engine takes is recorded as an event: a node started, a node
finished, a model was called, a result came back, a decision was made. The events
are written to an append-only tape on the server, one file per stream, and they are
never changed after they are written. This is the durable record of what happened.
It is what makes a run inspectable afterwards, and it is the same record you would
use for an audit.

The tape holds decisions and references, not bulk content. The text a model
produced, the message you sent, a file's contents: those go into a separate content
store, and the event carries a reference to them. So the tape stays small and
readable, and it still tells you everything that happened.

### The transient graph data

While a run is in flight, data is moving between nodes. A node's output sits in the
input buffer of whatever it feeds, waiting for the other inputs to arrive. Once the
node fires, it consumes those buffers and they are cleared. This data exists only
for the length of a run. It is the work in progress, not the record.

The distinction is worth holding onto: the tape is memory, the graph data is
scratch space. When you want to know what happened, you read the tape. When you
want to know what the engine is doing right now, you look at the graph.

## Projections

The tape records what happened, but a list of events is not something you can
work with. A projection is what turns the tape into a view. It reads the events
as they are written, keeps its own state, and renders a surface you can look at.

The chat you talk to is a projection. So the conversation is not the stream
itself; the stream is the record, and the projection is the view of that record.
That separation is what lets Spondere show the same run in more than one way
later, such as a dashboard over the same events.

### What decides which projections a stream has

The archetype declares them. When you open a stream, the client reads the
archetype behind the instance and builds one pane for each projection it names.
Nothing in the browser decides this, so two streams of the same instance show the
same projections, and changing the set is a change to the archetype rather than a
per-stream setting.

A stream viewport also always carries two panes that are not projections: a live
view of the graph, and the stream's config overrides.

### A projection can write back

A projection is not only a display. It can declare controls, which are the
surfaces that send data into a run. The chat's message box is one: typing in it
and pressing Send fires the trigger that starts the run. So a projection reads the
tape to show you what happened, and holds the controls that let you make something
happen.

### Where it runs

A projection runs on the client, beside the engine, not on the server. The server
stores events and serves them on request; it has no concept of a projection. The
client reduces the events into state, and the browser is sent that state and
re-renders. This is why the interface can update while a run is in flight.

### Live text versus finished text

One message reaches the projection from two places, and the projection decides
which one you are seeing.

While the model is producing an answer, text arrives token by token over a live
channel. Those tokens are part of the transient data, so they are never written to
the tape. When the model finishes, a completion event arrives on the tape carrying
a reference to the finished text. The projection marks the message as in progress
while tokens arrive, then as finished once the completion event lands.

That is why an answer grows in place and then settles. The same mechanism handles
reasoning output, which can be shown separately from the answer itself.

### What ships today

The chat projection is the only one. An archetype that names a projection the
build has no renderer for still opens a pane, and that pane says so rather than
failing silently. Building new projections is a later part of the platform, not
something the current interface offers.

## What you can see while it runs

Because the engine reports every step, the interface can show a run as it happens
rather than only when it finishes. A chat answer grows in place as tokens arrive.
Reasoning output can be shown separately from the answer. A stopped run keeps
whatever had already arrived and is labelled as stopped rather than silently
disappearing.

## Where this manual goes next

The [install page](install) gets Spondere running on your machine. The pages after
it set up a model, run the shipped example, and explain the window.
