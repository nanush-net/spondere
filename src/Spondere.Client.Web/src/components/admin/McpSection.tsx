import { useState } from "react";
import { Plus } from "lucide-react";
import { Button } from "../ui/Button";
import { McpServerCard } from "./McpServerCard";
import { useMcpServers } from "../../queries/useMcp";
import type { McpServerDefinition } from "../../types/mcp";

// A fresh, unsaved server. It lives only in this component's state until the
// user saves it; the id stays empty so the card knows to call Create rather
// than Update.
type DraftServer = McpServerDefinition & { draftKey: string };

let draftCounter = 0;

function newDraft(): DraftServer {
  draftCounter += 1;
  return {
    draftKey: `draft-${draftCounter}`,
    id: "",
    name: "",
    transport: "Stdio",
    startupConfig: null,
    serverUrl: null,
    authConfig: null,
    enabled: true,
  };
}

// The MCP admin surface: every registered server as a card, plus the action
// that registers another one.
export function McpSection() {
  const { data: servers, isLoading, isError } = useMcpServers();
  const [drafts, setDrafts] = useState<DraftServer[]>([]);

  const addDraft = () => setDrafts((current) => [...current, newDraft()]);
  const removeDraft = (draftKey: string) =>
    setDrafts((current) => current.filter((draft) => draft.draftKey !== draftKey));

  const stored = servers ?? [];
  const total = stored.length + drafts.length;

  return (
    <div className="mcp-surface">
      <div className="mcp-surface-header">
        <h2 className="mcp-surface-title">
          MCP Servers <span className="mcp-surface-count">{total}</span>
        </h2>
        <Button variant="solid" tone="primary" icon={Plus} onClick={addDraft}>
          Add Server
        </Button>
      </div>

      {isLoading && <p className="project-section-empty">Loading MCP servers…</p>}
      {isError && <p className="mcp-error">Could not load MCP servers.</p>}
      {!isLoading && !isError && total === 0 && (
        <p className="project-section-empty">
          No MCP servers registered. Add one to connect its tools.
        </p>
      )}

      <div className="mcp-server-list">
        {drafts.map((draft) => (
          <McpServerCard
            key={draft.draftKey}
            server={draft}
            draftKey={draft.draftKey}
            onDraftSaved={removeDraft}
            onDraftDiscarded={removeDraft}
          />
        ))}
        {stored.map((server) => (
          <McpServerCard key={server.id} server={server} />
        ))}
      </div>
    </div>
  );
}
