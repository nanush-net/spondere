import { McpSection } from './McpSection';

// The MCP viewport (outer tab). The surface is the servers list: one viewport,
// no inner tab layer, the same treatment as a catalog entity viewport.
export function McpViewport() {
  return (
    <div className="viewport-content">
      <McpSection />
    </div>
  );
}
