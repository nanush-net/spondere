# Spondere Client Web

The web UI for Spondere. React + TypeScript, built with Vite, served as static files by the ASP.NET Core client process.

## Architecture

- **Framework:** React + TypeScript
- **Build:** Vite
- **Transport:** SignalR - two hubs, two scopes
- **State:** TanStack Query (client data) + Zustand persist (UI-only state)
- **Layout:** FlexLayout
- **Canvas:** React Flow / xyflow
- **Primitives:** Radix UI + custom CSS (Moss & Stone theme)

## Development

Build the client web assets:

    npm run build

Output goes to `Spondere.Client/wwwroot/`. The client process serves these as static files.

See the project dev tooling (`Tooling/dev.sh`) for server and client process management.
