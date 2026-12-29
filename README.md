# Spondere

![License: AGPL-3.0](https://img.shields.io/badge/engine-AGPL--3.0-blue)
![License: Apache-2.0](https://img.shields.io/badge/plugins-Apache--2.0-green)

**Spondere gives you the freedom to own and operate your AI infrastructure, without artificial usage limits or feature paywalls.**

Spondere is an open-source engineering and operations platform for building, running, and managing AI agents and systems.

The open-source core includes everything needed to build and operate these systems: runtime, authoring tools, observability, governance, policy enforcement, and multi-user administration. No metered traces, seat restrictions, or separate paid operations layer. No phone-home.

![Spondere](docs/images/readme-image.png)

---

## What Spondere is for

- **Build** multiple systems on the same operational foundation, rather than assembling and maintaining a separate operational stack for each one.

- **Operate** personal, shared, or client AI systems on infrastructure you control.

- **Reuse and share** agents, graphs, components, archetypes, and configuration across projects and deployments.

- **Govern** agents access to files, tools, and external systems under explicit policies.

- **Audit** what agents did and why actions were allowed or rejected.

- **Deploy** systems that others can run, configure, extend, and administer independently.

---

## The Spondere environment

### One operational foundation

Spondere unifies the runtime, agent logic, resource management, policies, governance, observability, and administration into one operational environment.

Multiple agent systems can run on the same foundation, sharing infrastructure, resources, and administration instead of requiring a separate operational stack for each system.

### Agents as reusable data graphs

Spondere treats agents as data. You can build graphs as JSON, in a visual editor, or let agents read, write, and validate graph data.

Archetypes, instances, and other system components let you reuse and share that work across projects and deployments.

Systems can be extended and configured without rebuilding their underlying infrastructure.

![Graphs](docs/images/graphs.png)

### APIs and plugins

Spondere exposes APIs and plugin contracts for extending the environment. You can add custom nodes, tools, graph types, pool types, resources, and projections.

The plugin layer lets you extend the system without modifying its core. Node and plugin authors can use the Apache 2.0 contracts assembly so they can own their code.

![APIs](docs/images/apis.png)

### Event stream, projections, and observability

The event stream is the system's operational record. It records graph execution, configuration changes, policy decisions, and data mutations.

The event stream is the system's single source of truth. The runtime derives the data it needs to operate graphs from this record, and projections use the same record to produce views of system state and activity.

Projections turn the event stream into usable views of system state and activity. They can be used to inspect execution, present operational data, and build interfaces for working with the system. Projections are authored in code against an API that defines the projection rules.

![Projections](docs/images/projections.png)

### Governance and control

Every action that touches a resource passes through a deterministic policy gate. Access is denied by default unless explicitly allowed by policy.

Governance, observability, and multi-user administration are included in the open-source core.

There are no metered traces, artificial run limits, or paywall gated operations layer.

![Policy](docs/images/paths.png)

### Deployment and handover

Spondere runs on infrastructure you control.

Deployments can be transferred to another operator, who can configure, inspect, and administer the system independently without relying on the original developer for daily operation.

![Deployment](docs/images/reusable-deployment.png)

> Spondere is in alpha development and testing.

---

## Getting Started

If you are using Ollama, see [first run with Ollama](https://spondere.net/getting-started/first-run-with-ollama).

> [!WARNING]
> **Spondere does not ship as sandboxed software.** You are responsible for isolating the instance and its execution environment.
>
> Spondere's policy enforcement does not sandbox code execution. If you use shell-based MCP servers or run untrusted code, you should run the Spondere instance inside an appropriate sandbox.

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

- **Graph-based agents** - Agents and automations are logical graph systems, not just system prompts.

- **Graph data** - Graphs are JSON you can export, import, share, and let agents read, write, and validate.

- **Data-driven execution** - Nodes fire when their inputs are ready; independent nodes run concurrently.

- **Event stream** - Complete operational record of graph execution, policy decisions, configuration changes, and data mutations.

- **Projections** - Build views of system state and activity from the event stream through a code-based API.

- **Policy enforcement** - Every action that touches a resource passes through a default-deny gate.

- **Access control** - Centrally authored guardrails, access rules, and budgets.

- **Resource pools** - Manage parameters and resource access through configurable pools.

- **Multi-user support** - Administer users and share instances, and archetypes across users.

- **Extensibility** - C# APIs and Apache 2.0 plugin contracts for custom nodes, tools, and inference provider adapters.

- **Model providers** - Works with local and cloud OpenAI-compatible endpoints, with support for additional protocols.

- **MCP** - Connect tools and services over stdio and HTTP, including OAuth 2.0.

- **Agent collaboration** - Agent-to-agent messaging and sub-agent dispatching.

- **Context management** - Agent templates with self-managed context, compaction, and truncation.

- **Grounding** - Grounding nudge template for keeping long-running agents aligned with important directives.

- **Vision** - Vision model support.

- **Triggers** - Internal triggers are available, external triggers such as cron and webhooks are coming soon.

---

## Architecture

Two processes over localhost HTTP:

- **Client** - Engine, gate, node library, inference dispatch pool, ASP.NET Core host serving the web UI via SignalR.
- **Server** - Event store, content store, inference dispatch (server pool). Never loads node code, never references the engine.

See [ARCHITECTURE.md](ARCHITECTURE.md) for the full project layout and dependency graph.

![Architecture](docs/images/architecture.png)

---

## Roadmap

- External triggers
- Memory system
- Knowledge base systems
- Agents Evaluation suite
- Notification system for user feedback - toaster and log pane
- built-in containment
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
