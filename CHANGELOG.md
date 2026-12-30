# Changelog

All notable changes to Spondere are recorded here.

## [0.3.3] - 2026-12-29

### Added

- Pairing tokens can be issued for a selected listen address. The admin
  viewport lists the addresses the server is configured to listen on, and
  the issued token carries the selected one.

### Fixed

- Publishing, copying, or archiving a shared instance now moves the
  instance's tool and dispatch policy files with it, instead of leaving
  them behind in the private store. The copy carries its policy; a failed
  copy cleans up after itself.
- Chat shows a pending message immediately on send, while the send is
  still in flight.

## [0.3.2] - 2026-12-29

### Added

- OpenAI Responses API adapter (`oai-v1-responses`). Registers in the
  Standard profile. The request streams with `store: false`, the system
  prompt maps to `instructions`, and encrypted reasoning is captured and
  replayed on later turns. Incomplete responses return the partial output
  with the incomplete reason.
- Reasoning summaries are requested from the provider, so they stream into
  the thinking channel. When the provider does not stream them as deltas,
  the summary is recovered from the completed reasoning item.
- Tagged events can be excluded from the context window via the new
  `exclude_tags` input, with tool-call pairs excluded atomically.
- A dark gray theme. The light theme was polished.

### Changed

- Shipped templates carry a stable id. Archetype files are named after the
  archetype and instance files after the identity or function. Archetypes
  seed before instances and are wired by id. Import keeps the id and
  refuses a file whose id is already taken.

### Fixed

- Supersede-context edits no longer break provider schema validation.
  Adjacent same-role items are merged after removals, replacements stay
  out of tool-call groups, and the clean-references self-clean step is
  removed.
- Replayed encrypted reasoning items with no summary text are dropped with a
  warning instead of failing the request.
- Function tools send `strict: false`, so the endpoint does not force every
  property into `required`.

## [0.3.1] - 2026-12-23

### Added

- Multi-user support. Admins can manage users, sessions, and pairing tokens
  from an admin viewport. Users can change their own profile and password
  from a user viewport. Roles are looked up on sign-in and surfaced through
  `/auth/status`.
- Shared archetypes and instances. An owner or an admin can publish an
  archetype or instance to a shared store. Shared entries show a badge with
  the owner's name in the catalog and in the instance config header. Viewers
  see shared archetypes read-only with a clone action.
- Copy a shared instance or archetype into your private store with a fresh
  id. Copying an instance can also copy its archetype.
- Publishing an instance is refused when its profile references client-scope
  pool entries.
- Archiving a shared entity is admin-only. Shared entities are archived,
  never deleted.
- The bootstrap publishes the built-in template bundles as shared on the
  admin's first sign-in. Share failures are reported in a modal.
- Client secrets are sealed with vault-key envelope encryption.

### Changed

- Client auth reworked: role lookup on sign-in, and 401 responses sign the
  client out.
- The instances tab opens in the factory layout, with a fallback when the
  saved layout has no center tabs.
- Creating an entity with an existing id returns 409.

### Fixed

- Sign-in order, so `/auth/me` carries the new token.

## [0.3.0] - 2026-12-22

### Added

- Provider pools are now separate from endpoint pools and model pools. A
  provider entry holds the base URL and the API key. An endpoint entry holds
  the adapter. A model entry holds the provider model id. An instance selects
  one entry of each.
- The model picker fetches the model list from the provider when a model entry
  is added.
- The bootstrap ships pre-defined Ollama endpoints and provider models. It
  also ships archetype-only templates with archetype notes and instance
  descriptions.
- New built-in archetypes ship in the bootstrap: Agent Managed Context,
  Agent - Compaction, and Agent - Truncation. New built-in instances Codi and
  Spondi ship alongside them. They replace the old chat templates.
- Context management nodes were added. The set includes a compaction node, a
  thresholds node, a remove-tokens node, a remove-images node, a stamp-seq
  node, an instruction append node, a directive merge node, and an interval
  gate node that fires when a value passes a multiple of a configured
  interval.
- The agent can manage its own context. A supersede-context tool lets the
  model supersede its own context. The supersede node applies the result.
- A context size node outputs the token count of the context window on a
  port.
- A context branch node routes a window on a condition flag.
- The instruction append node supports a persistent instruction mode.
  Nudge-tagged instruction events render as a nudge chip in the chat
  projection.
- The chat projection shows a compaction chip for each tagged inference
  pass. The chip folds in the pass's tagged thinking traces and tool calls.
  The header shows the provider-reported usage.
- Streams can be organized into folders per instance in the roster and the
  project pane. Folder assignment and collapse state are per device.
- A light theme was added, with a theme menu, built-in themes, and user CSS
  themes from the themes folder. Theme preferences are stored per device in a
  preferences file and served by a preferences hub.
- Streams show an unread dot on their tab. A Done pill appears when the
  stream is done. The flag clears when the tab is focused.
- The canvas supports marquee selection and group dragging. Nodes, notes, and
  internal edges can be copied and pasted with remapped ids and waypoints
  (ctrl/cmd+c, ctrl/cmd+v, right-click menu). A multi-select context menu is
  added. Undo treats a multi-delete or paste as one unit.
- MCP servers moved from the admin panel to a dedicated MCP viewport.
- Archetypes can be exported and imported through the entity hub. Exporting
  with unsaved changes prompts a save first. The catalog has an archetype
  duplicate button.
- Value fields accept an optional tooltip, shown in the inspector.
- The events filter accepts comma-separated lists.
- The events tape supports sequence-range filtering.
- New nodes: `StringComposer`, `BoolAndNode`, `BoolInvertNode`, and a
  context fan-in family.
- The login, onboarding and pairing pages carry Spondere branding.
- `Widget.TextField` is a single-line field. `Widget.TextBox` is now the
  resizable text box.
- The node palette is resizable, and its category headers are restyled.
- The canvas zooms out to 0.1.
- Unresolvable edges render dashed with ghost endpoints. They can be selected
  and deleted from the canvas.

### Changed

- `ComponentScope.Local` is renamed to `Client`. `local/` pool references are
  now `client/`. Stored pool references must be updated.
- `BoolJoinNode`, `StringOrNode` and `ContextOrNode` are renamed to
  `BoolFanInNode`, `StringFanInNode` and `ContextFanInNode`. Archetypes that
  use the old node types must be updated.
- Graph convergence defaults to OR instead of AND.
- Pool-and-embedded value types are surfaced to config only when the graph
  author chooses. They are no longer surfaced automatically.
- The event `ContextTruncated` is renamed to `ContextReduced`. It now carries
  method, target, measured tokens and estimated share. The event
  `SummaryPromptInserted` is renamed to `InstructionInserted`.
- The docs moved out of this repository to a separate docs site. The README
  and install guides now link to spondere.net. The getting-started flow uses
  a provider, an endpoint and a model pool.
- The context supersession walk keeps the newest user message regardless of
  the supersede directive.
- An LLM finish reason of `load` now fails the node instead of completing it.
- Loops gain a default max iteration count.

### Fixed

- Locked tools no longer fail the tool policy save. Locked tools render as
  disabled in the policy UI.
- Graph tools from dedicated tool nodes are now added to an instance when the
  tool node is added to an existing instance.
- The event stream file reader no longer denies a stream when a corrupt or
  half-written tape line is present during policy gathering.
- The connection order input box no longer snaps to waypoints. Routed edges
  draw as rounded polylines.
- Archetype deletion works. The delete refusal modal shows instance names
  instead of ids.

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
