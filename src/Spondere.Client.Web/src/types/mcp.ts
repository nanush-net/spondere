// Wire types for the MCP admin surface. Mirrors the C# entities the client
// process sends over the SignalR hub. The transport enum arrives as its name
// ("Stdio" / "Http"), matching the string-enum converter on the hub.

export type McpTransportType = "Stdio" | "Http";

export interface McpHttpAuthConfig {
  parserId: string;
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
