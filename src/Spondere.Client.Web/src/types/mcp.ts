// Wire types for the MCP admin surface. Mirrors the C# entities the client
// process sends over the SignalR hub. The transport enum arrives as its name
// ("Stdio" / "Http"), matching the string-enum converter on the hub.

export type McpTransportType = "Stdio" | "Http";

export interface McpHttpAuthConfig {
  secretKey: string;
}

export interface McpServerDefinition {
  id: string;
  name: string;
  transport: McpTransportType;
  startupConfig: string | null;
  serverUrl: string | null;
  authConfig: McpHttpAuthConfig | null;
  enabled: boolean;
}

export interface McpToolDefinition {
  id: string;
  mcpServerId: string;
  mcpToolName: string;
  toolName: string;
  displayName: string;
  description: string;
  category: string;
  parameters: McpToolParameter[];
}

export interface McpToolParameter {
  parameterName: string;
  description: string;
  valueType: string;
  required: boolean;
  resource: string | null;
  action: string | null;
}

export type McpAuthStatus = "NotAuthorized" | "Authorized" | "Expired";

export interface McpAuthStatusResponse {
  status: McpAuthStatus;
  hasClientId: boolean;
  hasClientSecret: boolean;
}

// A tool as reported by an MCP server during discovery, before the admin
// maps its parameters and saves it as an McpToolDefinition.
export interface McpDiscoveredTool {
  name: string;
  description: string;
  inputSchema: unknown;
}

// The typed transport result the hub returns for MCP operations.
export interface McpTransportResult {
  success: boolean;
  summary: string | null;
  detail: string | null;
  resolutionTip: string | null;
}

// The typed transport result carrying a value.
export interface McpTransportResultOf<T> extends McpTransportResult {
  value: T | null;
}

// The outcome of updating a tool definition: the stored tool plus the
// adapter refresh result. If the server is not running, refreshResult
// has success=true but no adapter was swapped.
export interface UpdateMcpToolResult {
  tool: McpToolDefinition;
  refreshResult: McpTransportResult;
}
