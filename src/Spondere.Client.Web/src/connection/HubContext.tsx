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
import { createProjectsConnection } from "./projectsHub";
import { createPolicyConnection } from "./policyHub";
import { createGateConnection } from "./gateHub";
import { createStreamConnection } from "./streamHub";
import { queryKeys } from "../queries/keys";

export interface HubConnections {
  entity: HubConnection;
  run: HubConnection;
  editor: HubConnection;
  config: HubConnection;
  pool: HubConnection;
  projects: HubConnection;
  policy: HubConnection;
  gate: HubConnection;
  stream: HubConnection;
}

export const HubContext = createContext<HubConnections | null>(null);

// Takes QueryClient, creates all eight connections on mount, starts them,
// provides via context. On unmount, stops all eight connections - this makes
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
    const projects = createProjectsConnection(queryClient);
    const policy = createPolicyConnection(queryClient);
    const gate = createGateConnection(queryClient);
    const stream = createStreamConnection(queryClient);
    ref.current = { entity, run, editor, config, pool, projects, policy, gate, stream };

    void Promise.all([
      entity.start(),
      run.start(),
      editor.start(),
      config.start(),
      pool.start(),
      projects.start(),
      policy.start(),
      gate.start(),
      stream.start(),
    ]).then(() => {
      // Seed the initial connection state. onreconnected/onclose only fire on
      // a change, so the first successful start must set Connected explicitly.
      queryClient.setQueryData(queryKeys.connection(), "Connected");
      setHubs({ entity, run, editor, config, pool, projects, policy, gate, stream });
    });

    // Cleanup: stop all eight connections on unmount. StrictMode will unmount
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
      void projects.stop();
      void policy.stop();
      void gate.stop();
      void stream.stop();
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
