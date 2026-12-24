# Spondere Solution Architecture

## Projects

| Project | References | Role |
|---|---|---|
| `Spondere.Abstractions` | - | Plugin-boundary contracts assembly (Apache 2.0). The only assembly custom node authors reference. |
| `Spondere.Core` | - | Shared domain model: entities, events, protocol types, graph types, persistence interfaces, policy rule types, crypto (pairing, certificates). |
| `Spondere.Server` (exe) | Core, Abstractions, Inference | Server process: `FileEntityStore`, `FileEventStreamStore`, `FileContentStore`, `StoreRegistry`, `EventSequencer`, inference dispatch hosting, policy stores, auth (pairing tokens, session tokens, user store, token registry), HTTP endpoints. Never loads node code, never references Client. |
| `Spondere.Inference` | Abstractions | Shared inference adapter stack: `InferenceDispatcher`, `InferenceAdapterRegistry`, `OpenAIAdapter`, pool type definitions. Used by both client (local pool) and server (server pool). |
| `Spondere.Nodes` | Abstractions | Built-in node implementations. Dogfoods the plugin API — references Abstractions only. |
| `Spondere.Tools` | Abstractions | Built-in tool implementations (file operations, build runners, search, MCP tools). Dogfoods the tool API — references Abstractions only. |
| `Spondere.Client` (exe) | Core, Abstractions, Inference, Nodes, Tools | Client composition point: the single assembly that assembles the system. Engine (`Engine/`) and config pipeline (`Config/`) are folders, not separate assemblies. Hosts graph runtime, gate, projections, policy provider, tool execution, MCP client management, auth/pairing, and an ASP.NET Core web host serving the browser UI via SignalR hubs. Communicates with the server through `ServerTransport` and remote store adapters (`RemoteEntityStore`, `RemoteEventStreamStore`, `RemoteContentStore`, `RemoteInferenceDispatcher`, `RemotePoolStore`, `RemoteSecretStore`) over localhost HTTP. |
| `Spondere.Client.Web` | - | Browser UI: React + TypeScript, built with Vite. SignalR transport (entity, run, editor, config, pool, stream, filesystem, gate, mcp, policy, admin, user hubs), TanStack Query + Zustand, FlexLayout, React Flow, Radix UI. Builds to `artifacts/wwwroot`, which the client host serves as static files. Not a .NET assembly. |

## Process shape

Two processes: Client and Server, over localhost HTTP.

The **Server** owns shared data - catalog (archetypes, instances, promoted, projects), event streams, content, pools, policy stores, credentials - through `Store<T>` implementations. Archetypes and instances can be published to a shared store that layers over the per-user catalog: writes require the owner or an admin, archive is admin-only, and built-in template bundles are published as shared on the admin's first sign-in. It dispatches inference to cloud providers and handles auth (pairing flow, session token issuance, user store).

The **Client** is the harness: it runs graphs, executes tools against the local filesystem, evaluates the gate, manages MCP servers, and hosts the web UI. The engine and config pipeline are folders inside the client assembly, not separate projects. The client never references the server assembly; all server interaction flows through remote store adapters over HTTP.

The **Browser** connects only to the client process - never directly to the server. All operations (execution, catalog access, event streams, content) are proxied through the client's SignalR hubs. The client process keeps running during a browser disconnect; the browser refetches state on reconnect.
