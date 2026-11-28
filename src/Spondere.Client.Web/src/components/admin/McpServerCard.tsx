import { useEffect, useState } from "react";
import { Play, Square, Trash2 } from "lucide-react";
import { CollapsibleCard } from "../ui/CollapsibleCard";
import { CollapsibleSection } from "../ui/CollapsibleSection";
import { Button } from "../ui/Button";
import { Badge } from "../ui/Badge";
import { IconButton } from "../ui/IconButton";
import { Modal } from "../ui/Modal";
import { Tooltip } from "../ui/Tooltip";
import { LabeledField } from "../config/LabeledField";
import { McpToolMapping } from "./McpToolMapping";
import { mcpErrorMessage } from "../../lib/mcpError";
import {
  useCreateMcpServer,
  useUpdateMcpServer,
  useDeleteMcpServer,
  useStartMcpServer,
  useStopMcpServer,
  useMcpTools,
} from "../../queries/useMcp";
import type { McpServerDefinition, McpToolDefinition, McpTransportType } from "../../types/mcp";

interface McpServerCardProps {
  server: McpServerDefinition;
  // Present when the card is an unsaved draft the section is holding. The key
  // lets the section drop the draft once the server persists.
  draftKey?: string;
  onDraftSaved?: (draftKey: string) => void;
  onDraftDiscarded?: (draftKey: string) => void;
}

type ServerStatus = "Stopped" | "Running" | "Error";

// One MCP server: its connection fields, its lifecycle controls, and - once it
// is stored and its tools are known - the parameter mapping for each tool.
// A draft (no id yet) shows only the form; start/stop and tools appear once
// the server exists.
export function McpServerCard({ server, draftKey, onDraftSaved, onDraftDiscarded }: McpServerCardProps) {
  const [name, setName] = useState(server.name);
  const [transport, setTransport] = useState<McpTransportType>(server.transport);
  const [startupConfig, setStartupConfig] = useState(server.startupConfig ?? "");
  const [serverUrl, setServerUrl] = useState(server.serverUrl ?? "");
  const [parserId, setParserId] = useState(server.authConfig?.parserId ?? "google-oauth2");
  const [secretKey, setSecretKey] = useState(server.authConfig?.secretKey ?? "");
  const [enabled, setEnabled] = useState(server.enabled);
  const [status, setStatus] = useState<ServerStatus>("Stopped");
  const [lifecycleError, setLifecycleError] = useState<string | null>(null);
  const [confirmDelete, setConfirmDelete] = useState(false);

  const createServer = useCreateMcpServer();
  const updateServer = useUpdateMcpServer();
  const deleteServer = useDeleteMcpServer();
  const startServer = useStartMcpServer();
  const stopServer = useStopMcpServer();

  const isDraft = server.id === "";

  // Re-sync the form when the stored server changes underneath it (after a
  // save refetch, or a discard of the parent list). Drafts are owned by this
  // card, so they are not re-synced.
  useEffect(() => {
    if (isDraft) return;
    setName(server.name);
    setTransport(server.transport);
    setStartupConfig(server.startupConfig ?? "");
    setServerUrl(server.serverUrl ?? "");
    setParserId(server.authConfig?.parserId ?? "google-oauth2");
    setSecretKey(server.authConfig?.secretKey ?? "");
    setEnabled(server.enabled);
  }, [server, isDraft]);

  // Switching transport clears the fields that do not apply to the new one.
  const handleTransportChange = (next: McpTransportType) => {
    setTransport(next);
    if (next === "Stdio") {
      setServerUrl("");
      setParserId("google-oauth2");
      setSecretKey("");
    } else {
      setStartupConfig("");
    }
  };

  const buildPayload = (): McpServerDefinition => {
    const base: McpServerDefinition = {
      id: server.id,
      name: name.trim(),
      transport,
      startupConfig: transport === "Stdio" ? startupConfig : null,
      serverUrl: transport === "Http" ? serverUrl.trim() : null,
      authConfig:
        transport === "Http" && secretKey.trim() !== ""
          ? { parserId: parserId.trim() || "google-oauth2", secretKey: secretKey.trim() }
          : null,
      enabled,
    };
    return base;
  };

  const handleSave = () => {
    const payload = buildPayload();
    if (isDraft) {
      // The store requires a caller-assigned id; mint one here so the draft
      // stays id-less until the user commits it.
      const id = crypto.randomUUID().replace(/-/g, "");
      createServer.mutate(
        { ...payload, id },
        { onSuccess: () => draftKey !== undefined && onDraftSaved?.(draftKey) },
      );
      return;
    }
    updateServer.mutate(payload);
  };

  const handleDelete = () => {
    setConfirmDelete(false);
    deleteServer.mutate(server.id);
  };

  const handleStart = () => {
    setLifecycleError(null);
    startServer.mutate(server.id, {
      onSuccess: () => setStatus("Running"),
      onError: (error) => {
        setStatus("Error");
        setLifecycleError(mcpErrorMessage(error));
      },
    });
  };

  const handleStop = () => {
    setLifecycleError(null);
    stopServer.mutate(server.id, {
      onSuccess: () => setStatus("Stopped"),
      onError: (error) => {
        setStatus("Error");
        setLifecycleError(mcpErrorMessage(error));
      },
    });
  };

  // Unsaved-edit detection for an existing server: any field differing from
  // the stored definition means the form holds edits the store does not.
  const storedAuthConfig = server.authConfig;
  const hasUnsavedEdits =
    !isDraft &&
    (name !== server.name ||
      transport !== server.transport ||
      startupConfig !== (server.startupConfig ?? "") ||
      serverUrl !== (server.serverUrl ?? "") ||
      parserId !== (storedAuthConfig?.parserId ?? "google-oauth2") ||
      secretKey !== (storedAuthConfig?.secretKey ?? "") ||
      enabled !== server.enabled);

  const resetToStored = () => {
    setName(server.name);
    setTransport(server.transport);
    setStartupConfig(server.startupConfig ?? "");
    setServerUrl(server.serverUrl ?? "");
    setParserId(server.authConfig?.parserId ?? "google-oauth2");
    setSecretKey(server.authConfig?.secretKey ?? "");
    setEnabled(server.enabled);
  };

  const saveError = createServer.error ?? updateServer.error;
  const isSaving = createServer.isPending || updateServer.isPending;
  const headerName = name.trim() || "New MCP Server";

  return (
    <CollapsibleCard
      title={headerName}
      headerTrailing={
        !isDraft && (
          <>
            <Badge tone={status === "Running" ? "primary" : status === "Error" ? "danger" : "neutral"}>
              {status}
            </Badge>
            <IconButton
              icon={status === "Running" ? Square : Play}
              tooltip={status === "Running" ? "Stop server" : "Start server"}
              size={22}
              iconSize={12}
              onClick={status === "Running" ? handleStop : handleStart}
              disabled={startServer.isPending || stopServer.isPending}
            />
            <IconButton
              icon={Trash2}
              tooltip="Delete server"
              size={22}
              iconSize={12}
              onClick={() => setConfirmDelete(true)}
            />
          </>
        )
      }
    >
      {lifecycleError && <p className="mcp-error">{lifecycleError}</p>}

      <div className="mcp-name-transport">
        <LabeledField label="Name">
          <input
            className="text-input text-input--single"
            value={name}
            placeholder="Server name"
            onChange={(event) => setName(event.target.value)}
          />
        </LabeledField>

        <LabeledField label="Transport">
          <select
            className="select-input"
            value={transport}
            onChange={(event) => handleTransportChange(event.target.value as McpTransportType)}
          >
            <option value="Stdio">Stdio</option>
            <option value="Http">HTTP</option>
          </select>
        </LabeledField>
      </div>

      {transport === "Stdio" ? (
        <LabeledField label="Startup Config">
          <textarea
            className="text-input mcp-mono"
            rows={5}
            value={startupConfig}
            placeholder='{"command": "python", "args": ["-m", "mcp_shell_server"]}'
            spellCheck={false}
            onChange={(event) => setStartupConfig(event.target.value)}
          />
        </LabeledField>
      ) : (
        <>
          <LabeledField label="Server URL">
            <input
              className="text-input text-input--single"
              value={serverUrl}
              placeholder="https://example.com/mcp"
              onChange={(event) => setServerUrl(event.target.value)}
            />
          </LabeledField>
          <LabeledField label="Auth Parser ID">
            <select
              className="select-input"
              value={parserId}
              onChange={(event) => setParserId(event.target.value)}
            >
              <option value="google-oauth2">google-oauth2</option>
            </select>
          </LabeledField>
          <LabeledField label="Secret Key">
            <input
              className="text-input text-input--single"
              value={secretKey}
              placeholder="Name of the secret in the store"
              onChange={(event) => setSecretKey(event.target.value)}
            />
          </LabeledField>
        </>
      )}

      <div className="mcp-autostart">
        <Tooltip content="Start this server automatically when the client starts.">
          <label className="checkbox-input">
            <input
              type="checkbox"
              checked={enabled}
              onChange={(event) => setEnabled(event.target.checked)}
            />
            <span className="checkbox-input-label">Auto Start</span>
          </label>
        </Tooltip>
      </div>

      <div className="mcp-card-actions">
        {saveError && <span className="mcp-error">Could not save. {mcpErrorMessage(saveError)}</span>}
        {isDraft ? (
          <Button variant="ghost" tone="neutral" onClick={() => draftKey !== undefined && onDraftDiscarded?.(draftKey)}>
            Remove
          </Button>
        ) : (
          hasUnsavedEdits && (
            <Button variant="ghost" tone="neutral" onClick={resetToStored}>
              Discard
            </Button>
          )
        )}
        <Button variant="solid" tone="primary" onClick={handleSave} disabled={isSaving || name.trim() === ""}>
          {isSaving ? "Saving…" : "Save"}
        </Button>
      </div>

      {!isDraft && <McpToolsSection serverId={server.id} />}

      <Modal
        open={confirmDelete}
        onClose={() => setConfirmDelete(false)}
        title="Delete MCP Server"
        message={`Remove ${headerName}? This also removes its tool definitions.`}
        buttons={[
          { label: "Cancel", onClick: () => setConfirmDelete(false) },
          { label: "Delete", tone: "danger", onClick: handleDelete },
        ]}
      />
    </CollapsibleCard>
  );
}

// The tools the server reported, with their parameter mappings. Discovery is
// not wired yet (StartMcpServer throws), so the comparison against a discovered
// set is structured but inert: `discovered` stays null until the discovery path
// lands, and no warnings render.
function McpToolsSection({ serverId }: { serverId: string }) {
  const { data: tools, isLoading } = useMcpTools(serverId);
  const discovered: McpToolDefinition[] | null = null;
  const warnings = tools ? diffDiscoveredTools(tools, discovered) : [];

  return (
    <CollapsibleSection title="Discovered Tools" count={tools?.length ?? 0} countLabel="tools" defaultOpen={false}>
      {isLoading && <p className="project-section-empty">Loading tools…</p>}

      {!isLoading && tools && tools.length === 0 && (
        <p className="project-section-empty">
          No tools stored yet. Start the server to discover its tools.
        </p>
      )}

      {warnings.length > 0 && (
        <div className="mcp-warnings">
          {warnings.map((warning) => (
            <div key={warning} className="mcp-warning">
              <Badge tone="warning">Warning</Badge>
              <span>{warning}</span>
            </div>
          ))}
        </div>
      )}

      {tools?.map((tool) => (
        <McpToolMapping key={tool.id} tool={tool} />
      ))}
    </CollapsibleSection>
  );
}

// Compares stored tools against a discovery result. Returns one message per
// discrepancy. A null discovered set means discovery has not run, so nothing
// is reported - flagging every stored tool as missing would be noise.
function diffDiscoveredTools(
  stored: McpToolDefinition[],
  discovered: McpToolDefinition[] | null,
): string[] {
  if (discovered === null) return [];

  const warnings: string[] = [];
  const discoveredNames = new Set(discovered.map((tool) => tool.mcpToolName));
  const storedNames = new Set(stored.map((tool) => tool.mcpToolName));

  for (const tool of discovered) {
    if (!storedNames.has(tool.mcpToolName)) {
      warnings.push(`New tool discovered: ${tool.mcpToolName} - configure mapping`);
    }
  }

  for (const tool of stored) {
    if (!discoveredNames.has(tool.mcpToolName)) {
      warnings.push(`Tool no longer reported by server: ${tool.mcpToolName}`);
      continue;
    }
    const discoveredTool = discovered.find((candidate) => candidate.mcpToolName === tool.mcpToolName);
    if (!discoveredTool) continue;
    for (const param of discoveredTool.parameters) {
      const storedParam = tool.parameters.find((candidate) => candidate.parameterName === param.parameterName);
      if (!storedParam) {
        warnings.push(`Parameter '${param.parameterName}' changed in latest discovery`);
        continue;
      }
      if (storedParam.valueType !== param.valueType || storedParam.required !== param.required) {
        warnings.push(`Parameter '${param.parameterName}' changed in latest discovery`);
      }
    }
    for (const param of tool.parameters) {
      if (!discoveredTool.parameters.some((candidate) => candidate.parameterName === param.parameterName)) {
        warnings.push(`Parameter '${param.parameterName}' changed in latest discovery`);
      }
    }
  }

  return warnings;
}
