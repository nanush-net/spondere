# Spondere Solution Architecture

## Projects

| Project | References | Role |
|---|---|---|
| `Spondere.Abstractions` | - | Plugin-boundary contracts assembly (Apache 2.0). The only assembly custom node authors reference. |
| `Spondere.Core` | - | Shared domain model: entities, events, protocol types, validated graph. |
| `Spondere.Config` | Abstractions, Core | Config structure: type registry, config surface extraction, (Batch B) resolver, profile, validation. |
| `Spondere.Engine` | Abstractions, Core, Config | Graph walker. Executes nodes per the execution model. |
| `Spondere.Server` (exe) | Core, Abstractions, Inference | Server process: `FileEventStore`, `EventSequencer`, `EventStoreRegistry`, `FileContentStore`, inference dispatch hosting, HTTP endpoints. Never loads node code, never references Engine. |
| `Spondere.Inference` | Abstractions | Shared inference adapter stack: `InferenceDispatcher`, `OpenAIAdapter`. Used by both client (local pool) and server (server pool). |
| `Spondere.Nodes` | Abstractions | Built-in node implementations. Dogfoods the plugin API - references Abstractions only. |
| `Spondere.Client` | Core, Abstractions, Config, Engine, Inference, Nodes | Client composition point: engine, gate, `ServerTransport` + `RemoteEventStore` (seam interfaces over HTTP, D-DE-009). |
| `Spondere.Client.UI` | Client | Avalonia view layer: app shell, layout tree (D-UI-042), canvas, inspector, projections rendering. |
| `Spondere.Client.Desktop` (exe) | Client.UI, Client | Desktop host process (Avalonia bootstrap). |

## Process shape

Two processes: Client (harness: engine, gate, tools, Avalonia UI) and Server (Store&lt;T&gt;, event streams, content store, inference dispatch) over localhost HTTP. Bundled install = client launches server as child process.
