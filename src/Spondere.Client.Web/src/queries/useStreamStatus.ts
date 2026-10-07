import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";

// Global stream status map. The status bar (always mounted) owns the fetch of
// the current snapshot on connect - RosterHub.GetStreamStatuses - so a refresh
// or reconnect reflects runs already in flight. Live transitions merge in via
// the StreamStatusChanged push handler (rosterHub.ts). Global scope (D-UI-045).
export function useStreamStatuses(): Record<string, string> {
  const { roster } = useHubs();

  const { data } = useQuery<Record<string, string>>({
    queryKey: queryKeys.streamStatuses(),
    queryFn: () => roster.invoke("GetStreamStatuses"),
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });

  return data ?? {};
}

// Read-only selector for one stream's status. Owns no subscription - the
// status-bar owner (useStreamStatuses) fills the cache; roster rows read it.
export function useStreamStatus(streamId: string): string | null {
  const { data } = useQuery<Record<string, string>>({
    queryKey: queryKeys.streamStatuses(),
    enabled: false,
    staleTime: Infinity,
  });

  return data?.[streamId] ?? null;
}

// A stream is active while a run is in flight. "Running" is the only active
// status today; future lifecycle states (HITL, waiting) extend this predicate.
export function isActiveStatus(status: string | null): boolean {
  return status === "Running";
}
