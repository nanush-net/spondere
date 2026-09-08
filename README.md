# Spondere

Open source AI agent authoring platform and harness.

Status: alpha in development

## Projects

| Project | Role |
|---|---|
| `Spondere.Abstractions` | Plugin-boundary contracts (Apache 2.0). The only assembly custom node authors reference. |
| `Spondere.Core` | Shared domain model: entities, events, protocol types. |
| `Spondere.Engine` | Graph walker. Executes nodes per the execution model. |
| `Spondere.Server` | Server process: Store&lt;T&gt;, event streams, content store, inference dispatch. |
| `Spondere.Client` | Client composition point: engine, gate, and stores behind the protocol. |
| `Spondere.Client.UI` | Avalonia view layer: app shell, canvas, inspector, projections rendering. |
| `Spondere.Client.Desktop` | Desktop host process. |

## Licensing
- Engine and application: AGPL-3.0 - see [LICENSE](LICENSE)
- Plugin abstractions assembly (`Spondere.Abstractions`): Apache 2.0 - see [src/Spondere.Abstractions/LICENSE](src/Spondere.Abstractions/LICENSE). Custom node authors reference this assembly only.
- A CLA will be required for external contributions (in place before public contributions open).
