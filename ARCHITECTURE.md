# Spondere Solution Architecture

## Projects

| Project | References | Role |
|---|---|---|
| `Spondere.Abstractions` | - | Plugin-boundary contracts assembly (Apache 2.0). The only assembly custom node authors reference. |
| `Spondere.Core` | - | Shared domain model: entities, events, protocol types. |
| `Spondere.Engine` | Abstractions, Core | Graph walker. Executes nodes per the execution model. |
| `Spondere.Server` (exe) | Core | Server process: `FileEventStore`, `EventSequencer`, `EventStoreRegistry`, HTTP endpoints. Never loads node code. |
| `Spondere.Client` | Core, Abstractions, Engine | Client composition point: engine, gate, `ServerTransport` + `RemoteEventStore` (seam interfaces over HTTP, D-DE-009). |
| `Spondere.Client.UI` | Client | Avalonia view layer: app shell, canvas, inspector, projections rendering. |
| `Spondere.Client.Desktop` (exe) | Client.UI, Client | Desktop host process. |

## Process shape

Two processes: Client (harness: engine, gate, tools, Avalonia UI) and Server (Store&lt;T&gt;, event streams, content store, inference dispatch) over localhost HTTP. Bundled install = client launches server as child process.
