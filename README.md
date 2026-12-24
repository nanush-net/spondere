# Spondere

![License: AGPL-3.0](https://img.shields.io/badge/engine-AGPL--3.0-blue)
![License: Apache-2.0](https://img.shields.io/badge/plugins-Apache--2.0-green)

**Spondere** is an open-source unified platform for building, using, and managing AI agents, it is built as an event-sourced system where every action passes through deterministic policy enforcement.

![Spondere](docs/images/readme-image.png)

---

**Unified Platform**

Instead of stitching together a fragile stack of single-purpose SaaS product and custom tools, Spondere handles the entire agent lifecycle in one product.

In Spondere each agent is a harness you can build, download or share, you then use and manage all your agents and automations from a single tool, with full observability and control.

**Deterministic Action Enforcement**

Every resource touching action is routed through a deterministic gate evaluating the actions based on user defined policies. if the action is not approved or listed it is rejected at the gate before it is routed to the tools and resources.

**Graph Engine and Editor**

Build your own agents and automations as graphs with a visual editor or as data and the agent config UI builds itself automatically.

**Fully Transparent and Observable**

As the engine walks the graph or you change the live config, everything is recorded into an event stream, a raw tape of every action, gate, and data mutation. Every other system in Spondere is built on top of it, which is what makes the platform flexible robust and transparent.

**Customizable and Auto-Generated UIs**

The agent UI is a projection of the event stream tape, composed from building blocks.
You decide what it is: a chat, a dashboard, a control panel, or anything else your agent or automation needs.

**Open-Source**

Spondere is open source because AI tools are becoming fundamental infrastructure tools, and these tools should available to all, without model providers lock-in.

> Spondere is in Alpha Development and testing

---

## Getting Started

If you are using Ollama, see [first run with Ollama](https://spondere.net/getting-started/first-run-with-ollama).

### Install the released version

[Releases](https://github.com/nanush-net/spondere/releases)

Linux and macOS:

```bash
curl -fsSL https://raw.githubusercontent.com/nanush-net/spondere/main/install.sh | sh
```

Windows (PowerShell):

```powershell
irm https://raw.githubusercontent.com/nanush-net/spondere/main/install.ps1 | iex
```

The script installs the client and server into `~/.spondere/bin` and `~/.spondere-server/bin` (on Windows, the equivalent folders under your user profile). Both are added to your PATH. (Linux ARM64 is not supported yet)

Then, in two terminals:

```bash
spondere-server
```

```bash
spondere-client
```

Your browser opens to <http://localhost:9191>. See [First run](#first-run) below.

### Build from source

Prerequisites: .NET 10 SDK (`net10.0`), Node.js 20.19+ or 22.12+ (required by Vite 8).

```bash
git clone git@github.com:nanush-net/spondere.git
cd spondere

# Build the UI
cd src/Spondere.Client.Web
npm install
npm run build
cd ../..

# Run the server
dotnet run --project src/Spondere.Server

# In a second terminal, run the client
dotnet run --project src/Spondere.Client
```

### First run

1. Open Spondere at <http://localhost:9191> or <http://localhost:10091> if you are running from source.
2. Pair the client & server - copy the code from the server terminal and paste it in the UI
3. Create the first user - register the first user (this becomes the admin user)
4. Click the Pool icon in the left side bar
5. Create a provider pool, an endpoint pool and a model pool
6. Add a provider entry (base URL), an endpoint entry (adapter) and a model entry (provider model id), and set the API key on the provider entry
7. Select the model and the endpoint in the Instance config
8. Open the built-in agent template
9. Start working

## Docs

See the [Docs](https://spondere.net/) for detailed installation, setup and more.

Spondere ships with Ollama endpoints pre-defined, see [first run with Ollama](https://spondere.net/getting-started/first-run-with-ollama).

---

## Features

- Agents and automations are built as a graph. they are full logical units and not just a system prompt telling the LLM how to behave.
- Complete event stream record - every action, gate, and data mutation. It is the substrate every other system in Spondere is built on.
- Data-driven execution - nodes fire when their inputs are ready, independent nodes run concurrently
- Graphs are JSON you can export, import and share, and agents can read, write, and validate graphs
- Works with any OpenAI-compatible endpoint, local or cloud, and is built to add more provider protocols easily
- Simple C# API for custom nodes, tools, inference providers adapters with an Apache 2.0 contracts assembly so your code stays under your license.
- Internal triggers exist now, with external triggers like cron and webhooks coming soon
- Pools for parameters and resources access control
- Every agent action passes through a hard gate that denies by default unless you define it as allowed
- Guardrails, access rules, and budgets per user, team, and agent, with policy authored centrally and enforced structurally
- Multi-user support, an admin can create and connect new users and clients & instances and archetypes can be shared across users
- Agent to agent messages & sub-agents dispatching.
- Vision models support
- Agents templates with self-managed context, context compaction and context truncation
- Grounding nudge template, to ground long-running agents on important directives and guidelines
- MCP - stdio & HTTP with OAuth 2.0 flow

---

## Architecture

Two processes over localhost HTTP:

- **Client** - Engine, gate, node library, inference dispatch pool, ASP.NET Core host serving the web UI via SignalR.
- **Server** - Event store, content store, inference dispatch (server pool). Never loads node code, never references the engine.

See [ARCHITECTURE.md](ARCHITECTURE.md) for the full project layout and dependency graph.

---

## Roadmap

- External triggers
- Memory system
- Knowledge base systems
- Agents Evaluation suite
- Notification system for user feedback - toaster and log pane
- built-in sandboxing (dedicated OS user or internal containers) for agents actions and tools
- Projections authoring UI pane & Projections primitives for live data visualization & controls
- Standalone builds (self-contained runnable files)
- File viewers - PDF, HTML, Code files, image
- Governance: Projects, Users management, more policy & safety controls etc...
- Custom nodes via nodes protocol (language-agnostic node extensibility)

---

## Contributing

Best way to help ATM is by providing feedback, and opening issues when you find them.
In addition the current frontend code is the weakest link because I'm not an experienced frontend developer, so if you have any feedback about the frontend code it is highly appreciated if you drop in the [Discord](https://discord.gg/hWQCDSrfHU) and let me know of any advice or feedback you might have.

Not accepting pull requests yet. The architecture is still settling. Once it stabilizes, contributions will be welcome. Star the repo, open issues, and join [Discord](https://discord.gg/hWQCDSrfHU)

---

## Security

for security issues please do not open an issue and follow the guidelines in the [SECURITY](SECURITY.md) file

## License

Spondere uses dual licensing to keep the engine open while giving plugin authors a clean, permissive boundary.

- **Engine and application** - AGPL-3.0. See [LICENSE](LICENSE).
- **Plugin contracts** (`Spondere.Abstractions`) - Apache 2.0. See [src/Spondere.Abstractions/LICENSE](src/Spondere.Abstractions/LICENSE). Custom node authors reference this assembly only - your code stays under your license.

Copyright (c) 2026 Noam Toledano
