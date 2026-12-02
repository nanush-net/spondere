# Changelog

All notable changes to Spondere are recorded here.

## [0.1.2] - 2026-12-01

### Added

- Replace text tool. It finds text in a file and writes the replacement.
- Dynamic client registration (RFC 7591) in the MCP OAuth flow. A server that
  supports it issues the client credentials during authorization, so you no
  longer enter a client ID and secret by hand.
- Separate development and production port profiles, so both can run at the
  same time.

### Changed

- File writes are atomic. A crash during a write leaves the original file
  intact.
- The client resolves its data path the same way the server does.
- The MCP server card always offers Authorize. With dynamic registration there
  is no stored client ID to gate the button on.
- Updated the `ws` websocket dependency.

### Fixed

- Projection concurrency. Appends are serialized, published state is a
  snapshot, and content cache eviction is bounded.
- `FileReader` accepts pooled and embedded values, and the node is optional.
  Left empty, it passes an empty payload so it can feed an AND convergence
  node.
- Removed a stale entry from the server appsettings.
