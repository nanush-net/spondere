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
import { createRosterConnection } from "./rosterHub";
import { createStreamConnection } from "./streamHub";
import { queryKeys } from "../queries/keys";

export interface HubConnections {
  roster: HubConnection;
  stream: HubConnection;
}

export const HubContext = createContext<HubConnections | null>(null);

// Takes QueryClient, creates both connections on mount, starts them,
// provides via context. On unmount, stops both connections - this makes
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
    const roster = createRosterConnection(queryClient);
    const stream = createStreamConnection(queryClient);
    ref.current = { roster, stream };

    void Promise.all([roster.start(), stream.start()]).then(() => {
      // Seed the initial connection state. onreconnected/onclose only fire on
      // a change, so the first successful start must set Connected explicitly.
      queryClient.setQueryData(queryKeys.connection(), "Connected");
      setHubs({ roster, stream });
    });

    // Cleanup: stop both connections on unmount. StrictMode will unmount
    // and remount once on initial render - this ensures the first set of
    // connections is properly stopped before the second set is created.
    return () => {
      ref.current = null;
      setHubs(null);
      void roster.stop();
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