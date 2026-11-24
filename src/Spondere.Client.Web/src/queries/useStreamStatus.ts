import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import { HELD_STATUS } from "./useStreamHold";

// Global stream status map. The status bar (always mounted) owns the fetch of
// the current snapshot on connect - RunHub.GetStreamStatuses - so a refresh
// or reconnect reflects runs already in flight. Live transitions merge in via
// the StreamStatusChanged push handler (runHub.ts) and the gate hold pushes
// (gateHub.ts). Global scope.
export function useStreamStatuses(): Record<string, string> {
  const { run } = useHubs();

  const { data } = useQuery<Record<string, string>>({
    queryKey: queryKeys.streamStatuses(),
    queryFn: () => run.invoke("GetStreamStatuses"),
  });

  return data ?? {};
}

// Read-only selector for one stream's status. Owns no subscription - the
// status-bar owner (useStreamStatuses) fills the cache; roster rows read it.
export function useStreamStatus(streamId: string): string | null {
  const { data } = useQuery<Record<string, string>>({
    queryKey: queryKeys.streamStatuses(),
    enabled: false,
  });

  return data?.[streamId] ?? null;
}

// A stream is active while a run is in flight. "Running" is the only active
// status today; a pending gate hold also counts as active.
export function isActiveStatus(status: string | null): boolean {
  return status === "Running" || status === HELD_STATUS;
}

// A stream is waiting on a gate decision. Rows render this as the red
// "Held" pill in place of the run status.
export function isHeldStatus(status: string | null): boolean {
  return status === HELD_STATUS;
}
