import { useEffect, useMemo, useRef, useState } from "react";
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
  useSetMcpHttpCredentials,
  useMcpAuthStatus,
  useMcpRevokeAuth,
  useDeleteMcpServer,
  useStartMcpServer,
  useStopMcpServer,
  useMcpTools,
  useDiscoverMcpTools,
  useMcpRunningServers,
} from "../../queries/useMcp";
import type { McpServerDefinition, McpToolDefinition, McpToolParameter, McpTransportType, McpDiscoveredTool } from "../../types/mcp";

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
  const [clientId, setClientId] = useState("");
  const [clientSecret, setClientSecret] = useState("");
  const [enabled, setEnabled] = useState(server.enabled);
  const [lifecycleError, setLifecycleError] = useState<string | null>(null);
  const [confirmDelete, setConfirmDelete] = useState(false);

  const createServer = useCreateMcpServer();
  const updateServer = useUpdateMcpServer();
  const setCredentials = useSetMcpHttpCredentials();
  const deleteServer = useDeleteMcpServer();
  const revokeAuth = useMcpRevokeAuth();
  const startServer = useStartMcpServer();
  const stopServer = useStopMcpServer();
  const { data: runningServers } = useMcpRunningServers();
  const isRunning = runningServers?.includes(server.id) ?? false;
  const isDraft = server.id === "";
  const {
    data: authStatus,
    isLoading: authStatusLoading,
    isError: authStatusError,
    refetch: refetchAuthStatus,
  } = useMcpAuthStatus(server.id, transport === "Http" && !isDraft);
  const status: ServerStatus = lifecycleError ? "Error" : isRunning ? "Running" : "Stopped";

  // Re-sync the form when the stored server changes underneath it (after a
  // save refetch, or a discard of the parent list). Drafts are owned by this
  // card, so they are not re-synced.
  useEffect(() => {
    if (isDraft) return;
    setName(server.name);
    setTransport(server.transport);
    setStartupConfig(server.startupConfig ?? "");
    setServerUrl(server.serverUrl ?? "");
    setEnabled(server.enabled);
  }, [server, isDraft]);

  // Switching transport clears the fields that do not apply to the new one.
  const handleTransportChange = (next: McpTransportType) => {
    setTransport(next);
    if (next === "Stdio") {
      setServerUrl("");
      setClientId("");
      setClientSecret("");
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
      authConfig: null,
      enabled,
    };
    return base;
  };

  const handleSave = () => {
    const payload = buildPayload();
    const saveCredentials = (serverId: string) => {
      if (transport === "Http" && clientId.trim() !== "") {
        setCredentials.mutate(
          { serverId, clientId: clientId.trim(), clientSecret: clientSecret.trim() },
          { onSuccess: () => { setClientId(""); setClientSecret(""); } },
        );
      }
    };
    if (isDraft) {
      // The store requires a caller-assigned id; mint one here so the draft
      // stays id-less until the user commits it.
      const id = crypto.randomUUID().replace(/-/g, "");
      createServer.mutate(
        { ...payload, id },
        {
          onSuccess: () => {
            saveCredentials(id);
            if (draftKey !== undefined) onDraftSaved?.(draftKey);
          },
        },
      );
      return;
    }
    updateServer.mutate(payload, {
      onSuccess: () => saveCredentials(server.id),
    });
  };

  const handleDelete = () => {
    setConfirmDelete(false);
    deleteServer.mutate(server.id);
  };

  const handleStart = () => {
    setLifecycleError(null);
    startServer.mutate(server.id, {
      onSuccess: (result) => {
        if (result.success) {
          setLifecycleError(null);
        } else {
          setLifecycleError(`${result.summary}: ${result.detail}, ${result.resolutionTip}`);
        }
      },
      onError: (error) => {
        setLifecycleError(mcpErrorMessage(error));
      },
    });
  };

  const handleStop = () => {
    setLifecycleError(null);
    stopServer.mutate(server.id, {
      onSuccess: (result) => {
        if (result.success) {
          setLifecycleError(null);
        } else {
          setLifecycleError(`${result.summary}: ${result.detail}, ${result.resolutionTip}`);
        }
      },
      onError: (error) => {
        setLifecycleError(mcpErrorMessage(error));
      },
    });
  };

  // Unsaved-edit detection for an existing server: any field differing from
  // the stored definition means the form holds edits the store does not.
  const hasUnsavedEdits =
    !isDraft &&
    (name !== server.name ||
      transport !== server.transport ||
      startupConfig !== (server.startupConfig ?? "") ||
      serverUrl !== (server.serverUrl ?? "") ||
      clientId !== "" ||
      clientSecret !== "" ||
      enabled !== server.enabled);

  const resetToStored = () => {
    setName(server.name);
    setTransport(server.transport);
    setStartupConfig(server.startupConfig ?? "");
    setServerUrl(server.serverUrl ?? "");
    setClientId("");
    setClientSecret("");
    setEnabled(server.enabled);
  };

  const saveError = createServer.error ?? updateServer.error ?? setCredentials.error;
  const isSaving = createServer.isPending || updateServer.isPending || setCredentials.isPending;
  const headerName = name.trim() || "New MCP Server";

  return (
    <CollapsibleCard
      title={headerName}
      headerTrailing={
        <>
          {isDraft ? (
            <>
              <Button variant="ghost" tone="neutral" size="s" onClick={() => draftKey !== undefined && onDraftDiscarded?.(draftKey)}>
                Remove
              </Button>
              <Button variant="solid" tone="primary" size="s" onClick={handleSave} disabled={isSaving || name.trim() === ""}>
                {isSaving ? "Saving…" : "Save"}
              </Button>
            </>
          ) : (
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
              {hasUnsavedEdits && (
                <Button variant="ghost" tone="neutral" size="s" onClick={resetToStored}>
                  Discard
                </Button>
              )}
              <Button variant="solid" tone="primary" size="s" onClick={handleSave} disabled={isSaving || name.trim() === ""}>
                {isSaving ? "Saving…" : "Save"}
              </Button>
              <IconButton
                icon={Trash2}
                tooltip="Delete server"
                size={22}
                iconSize={12}
                onClick={() => setConfirmDelete(true)}
              />
            </>
          )}
        </>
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
          <LabeledField label="Client ID">
            <input
              className="text-input text-input--single"
              value={clientId}
              placeholder={!isDraft && authStatus?.hasClientId ? "Credential Stored" : "OAuth client id"}
              autoComplete="off"
              onChange={(event) => setClientId(event.target.value)}
            />

          </LabeledField>
          <LabeledField label="Client Secret">
            <input
              className="text-input text-input--single"
              type="password"
              value={clientSecret}
              placeholder={!isDraft && authStatus?.hasClientSecret ? "Credential Stored" : "OAuth client secret"}
              autoComplete="new-password"
              onChange={(event) => setClientSecret(event.target.value)}
            />

          </LabeledField>
          {!isDraft && (
            <div className="mcp-credentials-status">
              {authStatusLoading ? (
                <Badge tone="neutral">Checking…</Badge>
              ) : authStatus ? (
                <>
                  {authStatus.status === "Authorized" && (
                    <Badge tone="primary">Authorized</Badge>
                  )}
                  {authStatus.status === "NotAuthorized" && (
                    <Badge tone="neutral">Not authorized</Badge>
                  )}
                  {authStatus.status === "Expired" && (
                    <Badge tone="warning">Expired</Badge>
                  )}
                  <Button variant="ghost" tone="neutral" size="s" onClick={() => refetchAuthStatus()}>
                    Check status
                  </Button>
                  {authStatus.status === "Authorized" && (
                    <Button
                      variant="ghost"
                      tone="danger"
                      size="s"
                      onClick={() => revokeAuth.mutate(server.id)}
                      disabled={revokeAuth.isPending}
                    >
                      {revokeAuth.isPending ? "Revoking…" : "Revoke"}
                    </Button>
                  )}
                  {authStatus.hasClientId && authStatus.hasClientSecret && (
                    <Button
                      variant={authStatus.status === "Authorized" ? "ghost" : "solid"}
                      tone="primary"
                      size="s"
                      onClick={() => window.open(`/auth/mcp/login?serverId=${encodeURIComponent(server.id)}`, "_blank")}
                    >
                      {authStatus.status === "Authorized" ? "Re-authorize" : "Authorize"}
                    </Button>
                  )}
                </>
              ) : authStatusError ? (
                <>
                  <Badge tone="warning">Status unavailable</Badge>
                  <Button variant="ghost" tone="neutral" size="s" onClick={() => refetchAuthStatus()}>
                    Check status
                  </Button>
                </>
              ) : null}
            </div>
          )}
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

      {saveError && <p className="mcp-error">Could not save. {mcpErrorMessage(saveError)}</p>}

      {!isDraft && <McpToolsSection serverId={server.id} serverName={server.name} />}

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

// Maps a JSON Schema type to the .NET type name the gate resolves. Anything
// unrecognized falls back to string, which is the safest default for MCP args.
function valueTypeFromSchema(schema: unknown): string {
  const type = (schema as { type?: unknown } | null)?.type;
  switch (type) {
    case "string":
      return "System.String";
    case "integer":
      return "System.Int64";
    case "number":
      return "System.Double";
    case "boolean":
      return "System.Boolean";
    case "array":
      return "System.Object";
    case "object":
      return "System.Object";
    default:
      return "System.String";
  }
}

// Builds the draft definition for a discovered tool: the MCP tool name is the
// tool name, the category is the server name, and parameters come from the
// tool's JSON Schema. Nothing is persisted until the admin saves.
function draftFromDiscovered(tool: McpDiscoveredTool, serverId: string, serverName: string, id: string): McpToolDefinition {
  const schema = tool.inputSchema as { properties?: Record<string, unknown>; required?: unknown } | null;
  const properties = schema?.properties ?? {};
  const required = new Set(Array.isArray(schema?.required) ? (schema.required as string[]) : []);
  const parameters: McpToolParameter[] = Object.entries(properties).map(([parameterName, paramSchema]) => ({
    parameterName,
    description: (paramSchema as { description?: string })?.description ?? "",
    valueType: valueTypeFromSchema(paramSchema),
    required: required.has(parameterName),
    resource: null,
    action: null,
  }));

  return {
    id,
    mcpServerId: serverId,
    mcpToolName: tool.name,
    toolName: tool.name,
    displayName: tool.name,
    description: tool.description,
    category: serverName,
    parameters,
  };
}

// The tools the server reported, with their parameter mappings. The Discover
// button starts the server if needed and pulls the tool list it reports.
function McpToolsSection({ serverId, serverName }: { serverId: string; serverName: string }) {
  const { data: tools, isLoading } = useMcpTools(serverId);
  const discoverTools = useDiscoverMcpTools();
  const [discovered, setDiscovered] = useState<McpDiscoveredTool[] | null>(null);
  const [discoverError, setDiscoverError] = useState<string | null>(null);

  // Drafts for discovered tools that have no stored definition yet. Ids are
  // minted once per discovered tool name and kept stable across re-renders, so
  // an unsaved draft is not reset when the component re-renders.
  const draftIds = useRef(new Map<string, string>());
  const storedNamesKey = (tools ?? []).map((tool) => tool.mcpToolName).join("\n");
  const drafts = useMemo(
    () => {
      const storedNames = new Set(storedNamesKey ? storedNamesKey.split("\n") : []);
      return (discovered ?? [])
        .filter((tool) => !storedNames.has(tool.name))
        .map((tool) => {
          let id = draftIds.current.get(tool.name);
          if (!id) {
            id = crypto.randomUUID().replace(/-/g, "");
            draftIds.current.set(tool.name, id);
          }
          return draftFromDiscovered(tool, serverId, serverName, id);
        });
    },
    // draftIds is a stable ref; storedNamesKey captures the stored-name set.
    [discovered, storedNamesKey, serverId, serverName],
  );

  const warnings = tools && discovered ? diffDiscoveredTools(tools, discovered) : [];

  const handleDiscover = () => {
    setDiscoverError(null);
    discoverTools.mutate(serverId, {
      onSuccess: (result) => {
        if (result.success && result.value) {
          setDiscovered(result.value);
        } else if (!result.success) {
          setDiscoverError(`${result.summary}: ${result.detail}, ${result.resolutionTip}`);
        }
      },
      onError: (error) => {
        setDiscoverError(mcpErrorMessage(error));
      },
    });
  };

  return (
    <CollapsibleSection
      title={<>Discovered Tools <span className="section__count">{tools?.length ?? 0}</span></>}
      defaultOpen={false}
      headerTrailing={
        <Button
          variant="ghost"
          tone="neutral"
          size="s"
          onClick={handleDiscover}
          disabled={discoverTools.isPending}
        >
          {discoverTools.isPending ? "Discovering…" : "Discover"}
        </Button>
      }
    >
        {isLoading && <p className="project-section-empty">Loading tools…</p>}

        {discoverError && <p className="mcp-error">{discoverError}</p>}

        {!isLoading && tools && tools.length === 0 && drafts.length === 0 && (
          <p className="project-section-empty">
            No tools stored yet. Click Discover to find the server's tools, then save the mappings you want.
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

        {drafts.map((tool) => (
          <McpToolMapping key={tool.id} tool={tool} isDraft />
        ))}

        {tools?.map((tool) => (
          <McpToolMapping key={tool.id} tool={tool} />
        ))}
    </CollapsibleSection>
  );
}

// Compares stored tools against a discovery result by name. Parameter-level
// comparison needs the discovered inputSchema parsed, which is left out for
// now.
function diffDiscoveredTools(
  stored: McpToolDefinition[],
  discovered: McpDiscoveredTool[],
): string[] {
  const warnings: string[] = [];
  const discoveredNames = new Set(discovered.map((tool) => tool.name));
  const storedNames = new Set(stored.map((tool) => tool.mcpToolName));

  for (const tool of discovered) {
    if (!storedNames.has(tool.name)) {
      warnings.push(`New tool discovered: ${tool.name} - save a mapping to register it`);
    }
  }

  for (const tool of stored) {
    if (!discoveredNames.has(tool.mcpToolName)) {
      warnings.push(`Tool no longer reported by server: ${tool.mcpToolName}`);
    }
  }

  return warnings;
}
