import { useEffect } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { currentSessionToken } from "../store/authStore";
import { queryKeys } from "./keys";
import type { McpServerDefinition, McpToolDefinition, McpDiscoveredTool, McpTransportResult, McpTransportResultOf, UpdateMcpToolResult, McpAuthStatusResponse } from "../types/mcp";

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

// The auth status for one HTTP server: credential presence, authorization
// state, and token expiry. Read from the REST endpoint (not the hub), refreshed
// on mount, on window focus, on manual refetch, and when the OAuth completion
// tab signals through localStorage.
export function useMcpAuthStatus(serverId: string, enabled: boolean) {
  const { refetch, ...query } = useQuery<McpAuthStatusResponse>({
    queryKey: queryKeys.mcpAuthStatus(serverId),
    queryFn: async () => {
      const sessionToken = currentSessionToken();
      const response = await fetch(`/auth/mcp/status?serverId=${encodeURIComponent(serverId)}`, {
        headers: sessionToken ? { Authorization: `Bearer ${sessionToken}` } : {},
      });
      if (!response.ok) throw new Error("Failed to fetch MCP auth status");
      return (await response.json()) as McpAuthStatusResponse;
    },
    enabled,
    refetchOnWindowFocus: true,
    refetchOnMount: true,
  });

  useEffect(() => {
    function handleStorage(event: StorageEvent) {
      if (event.key !== "mcpAuthComplete" || !event.newValue) return;
      try {
        const parsed = JSON.parse(event.newValue) as { serverId?: string };
        if (parsed.serverId === serverId) {
          void refetch();
          localStorage.removeItem("mcpAuthComplete");
        }
      } catch {
        // Ignore malformed values.
      }
    }

    window.addEventListener("storage", handleStorage);
    return () => window.removeEventListener("storage", handleStorage);
  }, [serverId, refetch]);

  return { ...query, refetch };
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

// Stores the OAuth client credentials for an HTTP server. The credentials go
// to the secret store, not the server definition; the hub points the
// definition's auth config at the entry it writes.
export function useSetMcpHttpCredentials() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async ({ serverId, clientId, clientSecret }: { serverId: string; clientId: string; clientSecret: string }) =>
      await mcp.invoke<McpServerDefinition>("SetMcpHttpCredentials", serverId, clientId, clientSecret),
    onSuccess: (_definition, variables) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpServers() });
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpAuthStatus(variables.serverId) });
    },
  });
}

export function useUpdateMcpServer() {
  const { mcp } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (server: McpServerDefinition) =>
      await mcp.invoke<McpServerDefinition>("UpdateMcpServer", server),
    onSuccess: (server) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpServers() });
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpTools(server.id) });
      // A server rename rewrites the tools' category; the policy views group by it.
      queryClient.invalidateQueries({ predicate: (query) => query.queryKey[0] === "instances" && query.queryKey[2] === "toolPolicy" });
      queryClient.invalidateQueries({ predicate: (query) => query.queryKey[0] === "streams" && query.queryKey[2] === "toolPolicy" });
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

// Revokes the stored tokens for an HTTP server by calling the logout endpoint.
// The credentials (client id, client secret) stay; only the tokens are removed.
export function useMcpRevokeAuth() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (serverId: string) => {
      const sessionToken = currentSessionToken();
      const response = await fetch(`/auth/mcp/logout?serverId=${encodeURIComponent(serverId)}`, {
        method: "POST",
        headers: sessionToken ? { Authorization: `Bearer ${sessionToken}` } : {},
      });
      if (!response.ok) throw new Error("Failed to revoke MCP auth");
    },
    onSuccess: (_data, serverId) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.mcpAuthStatus(serverId) });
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
