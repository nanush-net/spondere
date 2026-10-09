# Spondere Client Web

The web UI for Spondere. React + TypeScript, built with Vite, served as static files by the ASP.NET Core client process.

## Architecture

- **Framework:** React + TypeScript (D-UI-046)
- **Build:** Vite (D-UI-051)
- **Transport:** SignalR - two hubs, two scopes (D-UI-045)
- **State:** TanStack Query (client data) + Zustand persist (UI-only state) (D-UI-049)
- **Layout:** FlexLayout (D-UI-047)
- **Canvas:** React Flow / xyflow (D-UI-048)
- **Primitives:** Radix UI + custom CSS (Moss & Stone theme) (D-UI-050)

## Development

Build the client web assets:

    npm run build

Output goes to `Spondere.Client/wwwroot/`. The client process serves these as static files.

See the project dev tooling (`Tooling/dev.sh`) for server and client process management.
