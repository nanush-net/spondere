import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { McpServerDefinition, McpToolDefinition, McpDiscoveredTool, McpTransportResult, McpTransportResultOf, UpdateMcpToolResult } from "../types/mcp";

// Every MCP read and write goes through the MCP hub. The server process owns
// the stores; the browser holds no copy it can drift.

// The ids of the servers whose transports are currently running.
export function useMcpRunningServers() {
  const { mcp } = useHubs();

  return useQuery<string[]>({
    queryKey: queryKeys.mcpRunningServers(),
    queryFn: async () => await mcp.invoke("ListRunningMcpServers"),
  });
}

// Every registered server.
export function useMcpServers() {
  const { mcp } = useHubs();

  return useQuery<McpServerDefinition[]>({
    queryKey: queryKeys.mcpServers(),
    queryFn: async () => await mcp.invoke("ListMcpServers"),
  });
}

// The tools one server reports, or every tool when serverId is null.
export function useMcpTools(serverId: string | null) {
  const { mcp } = useHubs();

  return useQuery<McpToolDefinition[]>({
    queryKey: queryKeys.mcpTools(serverId ?? "all"),
    queryFn: async () => await mcp.invoke("ListMcpTools", serverId),
  });
}

// Creates a server. The store persists the id the caller sends, so the caller
// mints it - a fresh id travels with the definition and comes back unchanged.
export function useCreateMcpServer() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (server: McpServerDefinition) =>
      await mcp.invoke<McpServerDefinition>("CreateMcpServer", server),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpServers() });
    },
  });
}

export function useUpdateMcpServer() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (server: McpServerDefinition) =>
      await mcp.invoke<McpServerDefinition>("UpdateMcpServer", server),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpServers() });
    },
  });
}

export function useDeleteMcpServer() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (id: string) => await mcp.invoke<boolean>("DeleteMcpServer", id),
    onSuccess: (_deleted, id) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpServers() });
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpTools(id) });
    },
  });
}

export function useCreateMcpTool() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (tool: McpToolDefinition) =>
      await mcp.invoke<UpdateMcpToolResult>("CreateMcpTool", tool),
    onSuccess: (result) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpTools(result.tool.mcpServerId) });
    },
  });
}

export function useUpdateMcpTool() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (tool: McpToolDefinition) =>
      await mcp.invoke<UpdateMcpToolResult>("UpdateMcpTool", tool),
    onSuccess: (result) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpTools(result.tool.mcpServerId) });
    },
  });
}

export function useDeleteMcpTool() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (tool: McpToolDefinition) =>
      await mcp.invoke<boolean>("DeleteMcpTool", tool.id),
    onSuccess: (_deleted, tool) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpTools(tool.mcpServerId) });
    },
  });
}

// Start and stop go through the same pair of hub methods. The hub returns a
// transport result; the caller reads `success` and surfaces the failure text
// on the server's status badge. On success the tools cache for the server is
// invalidated so a freshly started server's tools appear.
export function useStartMcpServer() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (serverId: string) => {
      return await mcp.invoke<McpTransportResult>("StartMcpServer", serverId);
    },
    onSuccess: (_result, serverId) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpTools(serverId) });
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpRunningServers() });
    },
  });
}

export function useStopMcpServer() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (serverId: string) => {
      return await mcp.invoke<McpTransportResult>("StopMcpServer", serverId);
    },
    onSuccess: (_result, serverId) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpTools(serverId) });
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpRunningServers() });
    },
  });
}

// Discovers the tools an MCP server reports. Starts the server if it is
// not running. Returns the discovered tools so the UI can show them and
// compare against stored definitions.
export function useDiscoverMcpTools() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (serverId: string) =>
      await mcp.invoke<McpTransportResultOf<McpDiscoveredTool[]>>("DiscoverMcpTools", serverId),
    onSuccess: (result) => {
      // Discovery can start the server as a side effect, so the running set may have changed.
      if (result.success) {
        queryClient.invalidateQueries({ queryKey: queryKeys.mcpRunningServers() });
      }
    },
  });
}
