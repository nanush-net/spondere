import {
  HubConnectionBuilder,
  type HubConnection,
} from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import type { ProjectionChange, ProjectionState } from "../types/wire";
import { queryKeys } from "../queries/keys";
import { buildTimeline, patchTimeline } from "../queries/chatTimeline";
import type { RunTimeline } from "../domain/timelineModel";
import { readStringField } from "../types/fieldAccess";

// Creates the StreamHub connection. Sets up push event handlers
// that merge projection state and run state into TanStack Query cache.
//
// Push wiring (set up once, not per-component):
//   "ProjectionStateChanged" (streamId, state, change) ->
//     full rebuild (change.isFull) replaces cached state;
//     otherwise applies the change deltas to cached state.
//
//   RunStateChanged -> removed (run status flows via StreamStatusChanged on RosterHub)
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

  connection.onreconnecting(() => {
    queryClient.setQueryData(queryKeys.connection(), "Reconnecting");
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
      const updatedNodeId = readStringField(updated, "node_id");
      const updatedRunId = readStringField(updated, "run_id");
      const idx = items.findIndex(
        (item) =>
          readStringField(item, "node_id") === updatedNodeId &&
          readStringField(item, "run_id") === updatedRunId,
      );
      if (idx >= 0) {
        items[idx] = updated;
      }
    }

    next.collectionSlots[collChange.slotName] = items;
  }

  return next;
}
