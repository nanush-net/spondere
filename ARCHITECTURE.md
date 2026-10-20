# Spondere Solution Architecture

## Projects

| Project | References | Role |
|---|---|---|
| `Spondere.Abstractions` | - | Plugin-boundary contracts assembly (Apache 2.0). The only assembly custom node authors reference. |
| `Spondere.Core` | - | Shared domain model: entities, events, protocol types, validated graph. |
| `Spondere.Config` | Abstractions, Core | Config structure: type registry, config surface extraction, resolver, profile, validation. |
| `Spondere.Engine` | Abstractions, Core, Config | Graph walker. Executes nodes per the execution model. |
| `Spondere.Server` (exe) | Core, Abstractions, Inference | Server process: `FileEventStore`, `EventSequencer`, `EventStoreRegistry`, `FileContentStore`, inference dispatch hosting, HTTP endpoints. Never loads node code, never references Engine. |
| `Spondere.Inference` | Abstractions | Shared inference adapter stack: `InferenceDispatcher`, `OpenAIAdapter`. Used by both client (local pool) and server (server pool). |
| `Spondere.Nodes` | Abstractions | Built-in node implementations. Dogfoods the plugin API - references Abstractions only. |
| `Spondere.Client` (exe) | Core, Abstractions, Config, Engine, Inference, Nodes | Client composition point: engine, gate, `ServerTransport` + `RemoteEventStore` (seam interfaces over HTTP). ASP.NET Core host (`Microsoft.NET.Sdk.Web`) serving the web UI assets + SignalR hub. |
| `Spondere.Client.Web` | - | Browser UI: React + TypeScript, built with Vite. SignalR transport (two hubs), TanStack Query + Zustand, FlexLayout, React Flow, Radix UI. Builds to `artifacts/wwwroot`, which the client host serves as static files. Not a .NET assembly. |

## Process shape

Two processes: Client (harness: engine, gate, tools, ASP.NET Core web host serving the browser UI) and Server (Store&lt;T&gt;, event streams, content store, inference dispatch) over localhost HTTP. Bundled install = client launches server as child process.
