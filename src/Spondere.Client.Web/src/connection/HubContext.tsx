import {
  createContext,
  useContext,
  useEffect,
  useRef,
  useState,
  type ReactElement,
  type ReactNode,
} from "react";
import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { createEntityConnection } from "./entityHub";
import { createRunConnection } from "./runHub";
import { createEditorConnection } from "./editorHub";
import { createConfigConnection } from "./configHub";
import { createPoolConnection } from "./poolHub";
import { createFilesystemConnection } from "./filesystemHub";
import { createPolicyConnection } from "./policyHub";
import { createGateConnection } from "./gateHub";
import { createStreamConnection } from "./streamHub";
import { createMcpConnection } from "./mcpHub";
import { createPreferencesConnection } from "./preferencesHub";
import { createAdminConnection } from "./adminHub";
import { createUserConnection } from "./userHub";
import { queryKeys } from "../queries/keys";

export interface HubConnections {
  entity: HubConnection;
  run: HubConnection;
  editor: HubConnection;
  config: HubConnection;
  pool: HubConnection;
  filesystem: HubConnection;
  policy: HubConnection;
  gate: HubConnection;
  stream: HubConnection;
  mcp: HubConnection;
  preferences: HubConnection;
  admin: HubConnection;
  user: HubConnection;
}

export const HubContext = createContext<HubConnections | null>(null);

// Takes QueryClient, creates all thirteen connections on mount, starts them,
// provides via context. On unmount, stops all thirteen connections - this makes
// StrictMode's double-mount safe: first mount creates + starts, unmount
// stops, second mount creates + starts again. No orphaned connections.
export function HubProvider({
  queryClient,
  children,
}: {
  queryClient: QueryClient;
  children: ReactNode;
}): ReactElement | null {
  const ref = useRef<HubConnections | null>(null);
  const [hubs, setHubs] = useState<HubConnections | null>(null);

  useEffect(() => {
    const entity = createEntityConnection(queryClient);
    const run = createRunConnection(queryClient);
    const editor = createEditorConnection(queryClient);
    const config = createConfigConnection(queryClient);
    const pool = createPoolConnection(queryClient);
    const filesystem = createFilesystemConnection(queryClient);
    const policy = createPolicyConnection(queryClient);
    const gate = createGateConnection(queryClient);
    const stream = createStreamConnection(queryClient);
    const mcp = createMcpConnection(queryClient);
    const preferences = createPreferencesConnection(queryClient);
    const admin = createAdminConnection(queryClient);
    const user = createUserConnection(queryClient);
    ref.current = { entity, run, editor, config, pool, filesystem, policy, gate, stream, mcp, preferences, admin, user };

    // The preferences hub is non-critical: a failure (e.g. the client process
    // predates the hub) must not take down boot. The theme falls back to the
    // cached choice and the menu to the built-ins. The rest are load-bearing:
    // if one of those fails, the app does not come up.
    preferences.start().catch((error: unknown) => {
      console.error("Preferences hub failed to start:", error);
    });

    void Promise.all([
      entity.start(),
      run.start(),
      editor.start(),
      config.start(),
      pool.start(),
      filesystem.start(),
      policy.start(),
      gate.start(),
      stream.start(),
      mcp.start(),
      admin.start(),
      user.start(),
    ]).then(() => {
      // Seed the initial connection state. onreconnected/onclose only fire on
      // a change, so the first successful start must set Connected explicitly.
      queryClient.setQueryData(queryKeys.connection(), "Connected");
      setHubs({ entity, run, editor, config, pool, filesystem, policy, gate, stream, mcp, preferences, admin, user });
    });

    // Cleanup: stop all thirteen connections on unmount. StrictMode will unmount
    // and remount once on initial render - this ensures the first set of
    // connections is properly stopped before the second set is created.
    return () => {
      ref.current = null;
      setHubs(null);
      void entity.stop();
      void run.stop();
      void editor.stop();
      void config.stop();
      void pool.stop();
      void filesystem.stop();
      void policy.stop();
      void gate.stop();
      void stream.stop();
      void mcp.stop();
      void preferences.stop();
      void admin.stop();
      void user.stop();
    };
  }, [queryClient]);

  if (!hubs) return null;

  return <HubContext.Provider value={hubs}>{children}</HubContext.Provider>;
}

export function useHubs(): HubConnections {
  const hubs = useContext(HubContext);
  if (!hubs) throw new Error("useHubs must be used within HubProvider");
  return hubs;
}
