import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { McpServerDefinition, McpToolDefinition } from "../types/mcp";

// Every MCP read and write goes through the MCP hub. The server process owns
// the stores; the browser holds no copy it can drift.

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
      await mcp.invoke<McpToolDefinition>("CreateMcpTool", tool),
    onSuccess: (tool) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpTools(tool.mcpServerId) });
    },
  });
}

export function useUpdateMcpTool() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (tool: McpToolDefinition) =>
      await mcp.invoke<McpToolDefinition>("UpdateMcpTool", tool),
    onSuccess: (tool) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpTools(tool.mcpServerId) });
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

// Start and stop go through the same pair of hub methods. Both throw at
// runtime while the transports are unimplemented; the caller surfaces the
// error message on the server's status badge. On success the tools cache for
// the server is invalidated so a freshly started server's tools appear.
export function useStartMcpServer() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (serverId: string) => {
      await mcp.invoke("StartMcpServer", serverId);
    },
    onSuccess: (_result, serverId) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpTools(serverId) });
    },
  });
}

export function useStopMcpServer() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (serverId: string) => {
      await mcp.invoke("StopMcpServer", serverId);
    },
    onSuccess: (_result, serverId) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpTools(serverId) });
    },
  });
}
