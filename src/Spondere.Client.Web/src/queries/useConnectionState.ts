import { useQuery } from "@tanstack/react-query";
import { queryKeys } from "./keys";
import type { ConnectionState } from "../types/connection";

// Browser-to-client hub link state, maintained in the TanStack cache by the
// entity connection handlers (entityHub.ts) and seeded on start (HubContext).
// Read-only: this hook never fetches.
export function useConnectionState(): ConnectionState {
  const { data } = useQuery<ConnectionState>({
    queryKey: queryKeys.connection(),
    enabled: false,
  });

  return data ?? "Connecting";
}
