# Spondere Solution Architecture

## Projects

| Project | References | Role |
|---|---|---|
| `Spondere.Abstractions` | - | Plugin-boundary contracts assembly (Apache 2.0). The only assembly custom node authors reference. |
| `Spondere.Core` | - | Shared domain model: entities, events, protocol types. |
| `Spondere.Engine` | Abstractions, Core | Graph walker. Executes nodes per the execution model. |
| `Spondere.Server` (exe) | Core | Server process: Store&lt;T&gt;, event streams, content store, inference dispatch. Never loads node code. |
| `Spondere.Client` | Core, Abstractions, Engine | Client composition point: engine, gate, and stores behind the protocol. |
| `Spondere.Client.UI` | Client | Avalonia view layer: app shell, canvas, inspector, projections rendering. |
| `Spondere.Client.Desktop` (exe) | Client.UI, Client | Desktop host process. |

Later additions: `Spondere.Safety` (gate, policy merge, path evaluator, PIP, HITL, budgets), `Spondere.Nodes` (built-in nodes as ordinary plugins), `Spondere.Client.Authoring` (node authoring), test projects at first test.

## Reference invariants

Enforced at compile time by the reference graph:

1. **Abstractions references nothing Spondere-internal.** It is the permissive public surface (Apache 2.0); no internal coupling can leak into plugin authors' builds.
2. **Server never references Abstractions or Engine.** The server never loads node code; it is the policy and data plane only.
3. **UI projects never reference Server.** The localhost HTTP protocol is the only path between client and server, via `Spondere.Client`.
4. **Client is the only composition point.** Engine, gate, and stores are composed behind the protocol in one place; nothing else wires them together.

## Process shape

Two processes: Client (harness: engine, gate, tools, Avalonia UI) and Server (Store&lt;T&gt;, event streams, content store, inference dispatch) over localhost HTTP. Bundled install = client launches server as child process.

## Design docs

Design documentation lives outside this repo (private during alpha). This file is the repo's structural map.