import { useEffect, useState } from "react";
import { Button } from "../ui/Button";
import { Badge } from "../ui/Badge";
import { useCreateMcpTool, useUpdateMcpTool } from "../../queries/useMcp";
import { mcpErrorMessage } from "../../lib/mcpError";
import type { McpToolDefinition, McpToolParameter } from "../../types/mcp";

interface McpToolMappingProps {
  tool: McpToolDefinition;
  // When true, the tool is not stored yet: saving creates it instead of updating it.
  isDraft?: boolean;
}

// The parameter mapping editor for one discovered tool. The tool's identity
// (name, description, value types, required flags) is read-only - the MCP
// server owns those. The admin assigns a resource and an action per parameter;
// anything left unmapped stays unmapped.
export function McpToolMapping({ tool, isDraft = false }: McpToolMappingProps) {
  const [parameters, setParameters] = useState<McpToolParameter[]>(tool.parameters);
  const createTool = useCreateMcpTool();
  const updateTool = useUpdateMcpTool();
  const saveTool = isDraft ? createTool : updateTool;

  // The tool prop is the store's copy. Re-sync the draft when the store's copy
  // changes (after a save, or after a refetch) so the editor never shows a
  // stale mapping beside a freshly loaded one.
  useEffect(() => {
    setParameters(tool.parameters);
  }, [tool]);

  const setResource = (index: number, resource: string) => {
    setParameters((current) =>
      current.map((param, i) =>
        i === index
          ? { ...param, resource: resource === "" ? null : resource, action: null }
          : param,
      ),
    );
  };

  const setAction = (index: number, action: string) => {
    setParameters((current) =>
      current.map((param, i) => (i === index ? { ...param, action: action === "" ? null : action } : param)),
    );
  };

  const save = () => {
    saveTool.mutate({ ...tool, parameters });
  };

  return (
    <div className="mcp-tool">
      <div className="mcp-tool-head">
        <span className="mcp-tool-name">{tool.mcpToolName}</span>
      </div>
      {tool.description && <p className="mcp-tool-desc">{tool.description}</p>}

      <table className="mcp-params">
        <thead>
          <tr>
            <th>Parameter</th>
            <th>Description</th>
            <th>Type</th>
            <th>Required</th>
            <th>Resource</th>
            <th>Action</th>
          </tr>
        </thead>
        <tbody>
          {parameters.map((param, index) => (
            <tr key={param.parameterName}>
              <td className="mcp-params__mono">{param.parameterName}</td>
              <td className="mcp-params__desc">{param.description}</td>
              <td className="mcp-params__mono">{param.valueType}</td>
              <td>
                <Badge tone={param.required ? "info" : "neutral"}>
                  {param.required ? "Required" : "Optional"}
                </Badge>
              </td>
              <td>
                <select
                  className="select-input"
                  value={param.resource ?? ""}
                  onChange={(event) => setResource(index, event.target.value)}
                >
                  <option value="">Unmapped</option>
                  <option value="Path">Path</option>
                </select>
              </td>
              <td>
                <select
                  className="select-input"
                  value={param.resource === "Path" ? param.action ?? "" : ""}
                  disabled={param.resource !== "Path"}
                  onChange={(event) => setAction(index, event.target.value)}
                >
                  {param.resource === "Path" ? (
                    <>
                      {param.action === null && (
                        <option value="" disabled>
                          Select…
                        </option>
                      )}
                      <option value="read">read</option>
                      <option value="write">write</option>
                    </>
                  ) : (
                    <option value="">—</option>
                  )}
                </select>
              </td>
            </tr>
          ))}
        </tbody>
      </table>

      <div className="mcp-tool-actions">
        {saveTool.isError && (
          <span className="mcp-error">
            Could not save mappings. {mcpErrorMessage(saveTool.error)}
          </span>
        )}
        <Button variant="solid" tone="primary" size="s" onClick={save} disabled={saveTool.isPending}>
          {saveTool.isPending ? "Saving…" : isDraft ? "Save Tool" : "Save Mappings"}
        </Button>
      </div>
    </div>
  );
}
