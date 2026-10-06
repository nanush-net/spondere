import {
  HubConnectionBuilder,
  type HubConnection,
} from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import type { ProjectionChange, ProjectionState } from "../types/wire";
import { queryKeys } from "../queries/keys";
import { buildTimeline, patchTimeline } from "../queries/chatTimeline";
import type { RunTimeline } from "../components/chat/weave";

// Creates the StreamHub connection. Sets up push event handlers
// that merge projection state and run state into TanStack Query cache.
//
// Push wiring (set up once, not per-component):
//   "ProjectionStateChanged" (streamId, state, change) ->
//     full rebuild (change.isFull) replaces cached state;
//     otherwise applies the change deltas to cached state.
//
//   "RunStateChanged" (streamId, status) ->
//     queryClient.setQueryData(queryKeys.runState(streamId), status)
//     (not wired in step 3 - no sender yet)
//
// Reconnect:
//   onreconnected -> queryClient.invalidateQueries() (refetch all active)
//   onreconnecting -> connection status (StatusBar reads state)
export function createStreamConnection(
  queryClient: QueryClient,
): HubConnection {
  const connection = new HubConnectionBuilder()
    .withUrl("/hubs/stream")
    .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
    .build();

  // placeholder: push event handlers
  connection.on(
    "ProjectionStateChanged",
    (streamId: string, state: ProjectionState, change: ProjectionChange) => {
      if (change.isFull) {
        queryClient.setQueryData(queryKeys.projection(streamId), state);
        queryClient.setQueryData(queryKeys.timeline(streamId), buildTimeline(state));
      } else {
        queryClient.setQueryData(
          queryKeys.projection(streamId),
          (prev: ProjectionState | undefined) => {
            if (!prev) return state;
            return applyProjectionChange(prev, state, change);
          },
        );
        // Derived timeline: patch only the runs named by the delta (O(changed)).
        queryClient.setQueryData(
          queryKeys.timeline(streamId),
          (prev: RunTimeline[] | undefined) => patchTimeline(prev, state, change),
        );
      }
    },
  );

  connection.on("RunStateChanged", (streamId: string, status: string) => {
    // placeholder - step 6 wires this after RunService fires events
    queryClient.setQueryData(queryKeys.runState(streamId), status);
  });

  connection.onreconnecting(() => {
    // placeholder - update connection status
  });

  connection.onreconnected(() => {
    queryClient.invalidateQueries();
  });

  return connection;
}

// Apply a ProjectionChange delta to cached state. Value slots carry only
// slot names in the change - the new values come from `state`. Collection
// changes carry the full added/updated items. Updated items are matched on
// node_id + run_id, which uniquely identifies a message within a slot.
function applyProjectionChange(
  prev: ProjectionState,
  state: ProjectionState,
  change: ProjectionChange,
): ProjectionState {
  const next: ProjectionState = {
    valueSlots: { ...prev.valueSlots },
    collectionSlots: { ...prev.collectionSlots },
    lastSeq: state.lastSeq,
  };

  // Update changed value slots - new values come from state, not change
  // (ProjectionChange carries slot names only, not values)
  for (const slotName of change.changedValueSlots) {
    next.valueSlots[slotName] = state.valueSlots[slotName];
  }

  // Apply collection changes
  for (const collChange of change.changedCollectionSlots) {
    const existing = prev.collectionSlots[collChange.slotName] ?? [];
    const items = [...existing];

    // Append added items
    for (const added of collChange.addedItems) {
      items.push(added);
    }

    // Update matched items (match on node_id + run_id)
    for (const updated of collChange.updatedItems) {
      const updatedNodeId = updated.fields["node_id"] as string;
      const updatedRunId = updated.fields["run_id"] as string;
      const idx = items.findIndex(
        (item) =>
          item.fields["node_id"] === updatedNodeId &&
          item.fields["run_id"] === updatedRunId,
      );
      if (idx >= 0) {
        items[idx] = updated;
      }
    }

    next.collectionSlots[collChange.slotName] = items;
  }

  return next;
}
