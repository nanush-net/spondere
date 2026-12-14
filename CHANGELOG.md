# Changelog

All notable changes to Spondere are recorded here.

## [0.2.0] - 2026-12-14

### Added

- Dispatch tool. An instance sends work to another instance or stream, and an
  empty call lists the agents it may dispatch to.
- Dispatch policy. Each instance controls which instances and streams it may
  dispatch to, set from the instance settings page.
- Instance orchestrator. A dispatched worker runs as its own stream, and its
  reply returns to the dispatcher.
- Archetype entry point binding, with validation that an archetype names one
  entry node.
- Pre-run termination triggers. `PreRunCompletedTriggerNode` and
  `PreRunAbortedTriggerNode` fire just before a run completes or aborts, so a
  graph can clean up and reset state.
- Stuck-run cleanup. A scan at startup finds runs left behind by a crash and
  cleans them up.
- Stale runtime detection, with a restart button in the viewport.
- Note node for the canvas, and inline editing of node notes and names.
- `BoolOrNode`.
- Variable defaults, seeded onto the tape when a stream is created.
- Activation input and value default on the write variable nodes.
- Copy stream ID button in the viewport header.

### Changed

- `ConditionNode` is renamed to `ActivationGateNode`. An archetype that uses
  the old node type must be updated.
- `LlmNode` port names changed.
- Nodes are organized into folders, namespaces, and categories.
- Dispatched messages and replies carry the instance and stream they came from,
  and agent messages read as user input in the receiving graph.
- Mid-run user messages interleave with assistant steps in the chat timeline,
  ordered by sequence.
- Chat send and stop are separate buttons instead of one button that changes.

### Fixed

- Chat timeline disappearing after a refresh or a cache eviction. Live content
  is rebuilt by re-binding reactivated projections to open content streams.
- Chat timeline run order, now stamped with a sequence on upsert-created items.
- A reused stream leaking its previous reply into a new dispatch.
- `CompoundTriggerNode` not accepting a string payload.
- File reference pool entry browser button not opening the file browser.
- MCP image tools sending images too large for the model. They now route
  through the image optimizer.
- Inference failure messages now include the provider response body.

## [0.1.5] - 2026-12-07

### Added

- Image support. Chat messages, event rows, and tool calls show image
  previews. Images are optimized on intake before they reach the model.
- File attachments in chat. Attach a file with the attachment button, or paste
  a screenshot from the clipboard, and the model receives the file name with
  its content.
- Multi-select in the file picker, so one pick returns several files.
- `view_image` tool. The model reads a jpg, png, gif, or webp file and sees it.
- `dotnet_build` and `npm_run_build` tools. A build reports its errors back to
  the model instead of the full log. These are temporary, and they stay until
  the full command execution capability arrives.
- Compound trigger node. `CompoundTriggerNode` receives a message together with its attachments as
  one event: the message text first, then one content entry per attachment in
  order. The output port carries the message text.
- `FileContentReader` node.
- Stream ordering in the roster and the projects view.

### Changed

- Content travels as structured multi-part payloads. A message, a tool result,
  and an event can carry text and binary parts together, and each part keeps
  its media type and file name.
- The projects hub became the filesystem hub, and file previews resolve
  through the content cache.

### Fixed

- Pasting a folder path into the chat input treated the folder as an
  attachment. Pasted paths are now classified first: a file becomes an
  attachment, and a folder stays in the field as text.

## [0.1.4] - 2026-12-05

### Added

- Event filters. The event pane searches the whole tape by event type, node
  type, node, and time range.
- The status bar shows the client's build version. The version names the release
  it was built from, and the short commit id tells you the exact source.
- Viewport headers show each label inline with its value.

### Changed

- Events are listed newest first, and the scroll position holds while a stream
  updates.
- Code block theme colors moved into a CSS token layer.
- Interface colors and chat message styling pass.

### Fixed

- Memory growth during long runs. Projection updates now carry only what
  changed, coalesce per stream and projection on a 50 ms flush, and the browser
  applies each change directly with memoized chat rendering. A closed connection
  releases its stream references, and a projection update older than the
  browser's cached sequence is dropped on reconnect instead of overwriting newer
  state.
- The gate hold modal froze the entire interface. Hold modals are now scoped to
  the viewport that raised them, so the rest of the interface stays usable.

## [0.1.3] - 2026-12-03

### Added

- Token usage for each inference call, shown in the chat. Input, output, and
  total tokens always appear. Cached, cache-write, reasoning, audio, and
  tool-use tokens appear when the provider reports them.
- Syntax highlighting for code blocks in chat messages.

### Changed

- Chat styling pass. Message spacing, markdown heading sizes, collapsible chip
  spacing, and the base background color.

## [0.1.2] - 2026-12-01

### Added

- Replace text tool. It finds text in a file and writes the replacement.
- Dynamic client registration (RFC 7591) in the MCP OAuth flow. A server that
  supports it issues the client credentials during authorization, so you no
  longer enter a client ID and secret by hand.
- Separate development and production port profiles, so both can run at the
  same time.

### Changed

- File writes are atomic. A crash during a write leaves the original file
  intact.
- The client resolves its data path the same way the server does.
- The MCP server card always offers Authorize. With dynamic registration there
  is no stored client ID to gate the button on.
- Updated the `ws` websocket dependency.

### Fixed

- Projection concurrency. Appends are serialized, published state is a
  snapshot, and content cache eviction is bounded.
- `FileReader` accepts pooled and embedded values, and the node is optional.
  Left empty, it passes an empty payload so it can feed an AND convergence
  node.
- Removed a stale entry from the server appsettings.
