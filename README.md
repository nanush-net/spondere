# Spondere

![License: AGPL-3.0](https://img.shields.io/badge/engine-AGPL--3.0-blue)
![License: Apache-2.0](https://img.shields.io/badge/plugins-Apache--2.0-green)

Spondere is a harness building infrastructure software for domain-specific agents and automations. An authoring, management and governance platform with a visual editor, built on a graph engine with structural hard gates and full observability.

You compose agents and automations as graphs with a visual editor or as data. Configuration UI is built automatically from the graph's properties.
The graph engine records a complete event tape on every run.

The interface your users see is a projection of the event tape, composed of building blocks the graph declares. You decide what it is: a chat, a dashboard, a control panel, or anything else your agent or automation needs.

Graphs export and import as JSON for sharing, versioning and agent generation. Standalone executable exports are on the roadmap.

> Alpha: authoring works today, management is in progress, governance is planned. See the roadmap below.

> Spondere is in Alpha Development and testing

![Spondere](docs/images/readme-image.png)

---

## How It Works

As the engine walks the graph it records an event stream on every step, every action and configuration change, so you get full provenance for debugging, observability and audit with no extra setup.

Configurations input UI and the projections UI are derived from what the nodes declare and are fully customizable.

Spondere works with any OpenAI-compatible endpoint, local or cloud, and is easily extensible to more provider protocols.

The backend is written in C#. The node API is simple to build with, and a language-agnostic node protocol is on the roadmap.

---

## Getting Started

### Prerequisites

- .NET 10 SDK (`net10.0`)
- Node.js 20.19+ or 22.12+ (required by Vite 8)

### Clone

```bash
git clone git@github.com:nanush-net/spondere.git
cd spondere
```

### Build the UI

```bash
cd src/Spondere.Client.Web
npm install
npm run build
cd ../..
```

The build writes to `artifacts/wwwroot`, which the client host serves as static files.

### Run the server

In one terminal, from the repo root:

```bash
dotnet run --project src/Spondere.Server
```

### Run the client

In a second terminal, from the repo root:

```bash
dotnet run --project src/Spondere.Client
```

Open <http://localhost:9191>. The server listens on 9192.

### First run

1. Open Spondere - <http://localhost:9191>
2. Create a new endpoint pool & model pool
3. Create a new endpoint & model entries
4. Select the model in the Instance config
5. Open the built-in chat template
6. Chat

To build from source see the Docs

---

## Features

- **Build the harness, not just the prompt** - An agent in Spondere is not a markdown file with a system prompt and some variables. It is a full logical graph. You define the flow, the agentic loops, the decision points. Build an agent that manages its own context with multiple LLMs, a decision model and an embedder working together, or any other architecture you can draw. Every graph is a different agent with wildly different behavior.


- **UI that builds itself** - Config inputs UI emerge automatically from the graph. Projections UI - are customizable and can create any chat UI, dashboards, control panels. No UI code to write to get a working tool, and fully customizable when you want to take control.


- **Run in Spondere or export** - Agents and automations work naturally inside the platform.
  Graphs can be exported and imported as simple JSON for sharing, versioning, and agents generation.
  Deployment is on the Roadmap and any graph, instance or bundle will exports as a single self-contained executable app. The file will carry its own logic, engine runtime, config surface and interface.


- **Full-fidelity event stream record** - This is not logging. Other platforms record a summary of what happened. Spondere records everything, every step the engine took, every config change, every piece of content generated and edited, every gate decision. It is the engine's operational data, not a probe into it. Uncompromised and complete down to the detail, it doubles as your audit trail, debug trace and observability into everything with no extra setup.


- **Structural hard gates** - [next item in the road map] Safety is not a prompt asking the model to behave. Every resource-touching operation, file access, command execution, tool calls, passes through a single enforcement point that denies by default. Deterministic, not probabilistic. You define what is allowed, the engine enforces it.


- **Dockable UI** - Every panel in the workspace is dockable. Arrange the editor into whatever layout fits your workflow.


- **Governance for teams and organizations** - [on the road map] Set up guardrails, access rules and budgets for your teams from one place. Define who can do what, where, and at what cost, per user, per team, per agent. IT admins get a real governance layer. Policy is authored centrally and enforced structurally.


- **Data-driven execution** - Nodes fire when their inputs are ready, independent nodes run concurrently. No pre-set order, the data drives the walk. Graphs are simple JSON data structures, so agents themselves can read, write and generate new graphs, which means they can self improve over time.


- **Any provider, any model** - Works with any OpenAI-compatible endpoint today, local or cloud or mixed. More provider protocols coming, and the architecture is built to add them cleanly.


- **Extend with custom nodes** - Build nodes in C# against a clean Apache 2.0 contracts assembly. Your code stays under your license. A language-agnostic node protocol is on the roadmap.


- **Triggers** - Chat triggers today. Webhook, cron and more triggers on the way.

---

## Architecture

Two processes over localhost HTTP:

- **Client** - Engine, gate, node library, inference dispatch pool, ASP.NET Core host serving the web UI via SignalR.
- **Server** - Event store, content store, inference dispatch (server pool). Never loads node code, never references the engine.

See [ARCHITECTURE.md](ARCHITECTURE.md) for the full project layout and dependency graph.

---

## Roadmap

**Next**

- Gate enforcement: file system access, path restrictions, command control
- Execution loops (retry, reflection, iteration)
- Tool calling and MCP support
- HITL for supervised actions

**Then**

- Engine and UI cleanup, internal reorganization

**After that (options being evaluated)**

- Webhooks, Cron and other external triggers hooked into the existing Trigger System
- Memory system (persistence across sessions)
- Governanace: Projects, Workspaces, Users & Auth, more policy & safety controls etc...
- Custom authored projections UI
- Projections primitives for live data visualization & controls
- Standalone builds (self-contained runnable files)
- Agents Evaluation suite
- File viewers - PDF, HTML, Code files, image
- Custom nodes via nodes protocol (language-agnostic node extensibility)

---

## Contributing

Not accepting pull requests yet. The architecture is still settling. Once it stabilizes, contributions will be welcome. Star the repo, open issues, and join [GitHub Discussions](https://github.com/nanush-net/spondere/discussions) in the meantime.

---

## License

Spondere uses dual licensing to keep the engine open while giving plugin authors a clean, permissive boundary.

- **Engine and application** - AGPL-3.0. See [LICENSE](LICENSE).
- **Plugin contracts** (`Spondere.Abstractions`) - Apache 2.0. See [src/Spondere.Abstractions/LICENSE](src/Spondere.Abstractions/LICENSE). Custom node authors reference this assembly only - your code stays under your license.

Copyright (c) 2026 Noam Toledano
