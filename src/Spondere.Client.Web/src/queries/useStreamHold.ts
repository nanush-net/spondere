import { useQuery, type QueryClient } from "@tanstack/react-query";
import { queryKeys } from "./keys";
import type { GateHold } from "../types/gate";

// A pending hold plus the stream status it displaced, so a resolve can put
// the pill back without waiting for the next server push.
export interface PendingGateHold {
  hold: GateHold;
  previousStatus: string | null;
}

// Pending gate holds, keyed by stream id. The gate hub fills it from the
// GateHold push (gateHub.ts); the hold modal reads it. A stream has at most
// one pending hold - the gate queues within a stream. There is no fetch
// endpoint: the cache starts empty and only the pushes fill it.
export function useStreamHold(streamId: string): GateHold | null {
  const { data } = useQuery<Record<string, PendingGateHold>>({
    queryKey: queryKeys.gateHolds(),
    enabled: false,
  });

  return data?.[streamId]?.hold ?? null;
}

// The whole pending-holds map, for surfaces that aggregate over streams
// (instance rows ask "is any of my streams held?").
export function useStreamHolds(): Record<string, PendingGateHold> {
  const { data } = useQuery<Record<string, PendingGateHold>>({
    queryKey: queryKeys.gateHolds(),
    enabled: false,
  });

  return data ?? {};
}

// Record a new hold and mark the stream's pill Held. Keeps the original
// previous status if a hold is already pending for the stream.
export function addGateHold(
  queryClient: QueryClient,
  hold: GateHold,
): void {
  const statuses = queryClient.getQueryData<Record<string, string>>(
    queryKeys.streamStatuses(),
  );
  queryClient.setQueryData<Record<string, PendingGateHold>>(
    queryKeys.gateHolds(),
    (old) => ({
      ...old,
      [hold.streamId]: {
        hold,
        previousStatus: old?.[hold.streamId]?.previousStatus ?? statuses?.[hold.streamId] ?? null,
      },
    }),
  );
  queryClient.setQueryData<Record<string, string>>(
    queryKeys.streamStatuses(),
    (old) => ({ ...(old ?? {}), [hold.streamId]: HELD_STATUS }),
  );
}

// Clear a resolved hold everywhere it is visible: drop the payload, restore
// the stream's previous pill status, and invalidate the status query so the
// server's truth wins. Used by the GateHoldResolved push and by the resolving
// tab's own success path, so both converge on the same state.
export function clearGateHold(
  queryClient: QueryClient,
  requestId: string,
): void {
  const holds = queryClient.getQueryData<Record<string, PendingGateHold>>(
    queryKeys.gateHolds(),
  );
  const entry = holds
    ? Object.entries(holds).find(([, pending]) => pending.hold.requestId === requestId)
    : undefined;

  if (entry) {
    const [streamId, pending] = entry;
    queryClient.setQueryData<Record<string, PendingGateHold>>(
      queryKeys.gateHolds(),
      (old) => {
        if (!old) return old;
        const next = { ...old };
        delete next[streamId];
        return next;
      },
    );
    queryClient.setQueryData<Record<string, string>>(
      queryKeys.streamStatuses(),
      (old) => {
        const next = { ...(old ?? {}) };
        if (pending.previousStatus === null) delete next[streamId];
        else next[streamId] = pending.previousStatus;
        return next;
      },
    );
  }

  void queryClient.invalidateQueries({ queryKey: queryKeys.streamStatuses() });
}

// The status a held stream reports while the hold is pending.
export const HELD_STATUS = "Held";
