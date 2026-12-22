import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import { HELD_STATUS } from "./useStreamHold";
import type { EventStream } from "../types/entities";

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

// The tones the pill helpers hand back; a subset of the Badge tones.
export type PillTone = "neutral" | "primary" | "info" | "danger";

// The stream pill in one place, shared by the roster row and the viewport
// header: Held outranks everything, a live run outranks the unread flag, and
// an unread stream reads Done (or Aborted, when the last run failed) until the
// user focuses its tab. Aborted stays danger-toned either way.
export function streamPill(
  status: string | null,
  unread: boolean,
): { label: string; tone: PillTone } {
  if (isHeldStatus(status)) return { label: "Held", tone: "danger" };
  if (isActiveStatus(status)) return { label: "Running", tone: "info" };
  if (unread) {
    return status === "Aborted"
      ? { label: "Aborted", tone: "danger" }
      : { label: "Done", tone: "primary" };
  }
  if (status === "Aborted") return { label: "Aborted", tone: "danger" };
  return { label: "Idle", tone: "neutral" };
}

// The instance-row aggregate pill: an instance runs through its streams, so
// the row reports the worst of the set. A hold outranks a live run, a live run
// outranks an unseen finished run, and an unseen finished run (Done) outranks
// Idle. Shared by the roster and projects-pane instance rows.
export function instancePill(
  streams: EventStream[],
  statuses: Record<string, string>,
): { label: string; tone: PillTone } {
  if (streams.some((stream) => isHeldStatus(statuses[stream.id] ?? null)))
    return { label: "Held", tone: "danger" };
  if (streams.some((stream) => isActiveStatus(statuses[stream.id] ?? null)))
    return { label: "Running", tone: "info" };
  if (streams.some((stream) => stream.unread)) return { label: "Done", tone: "primary" };
  return { label: "Idle", tone: "neutral" };
}
