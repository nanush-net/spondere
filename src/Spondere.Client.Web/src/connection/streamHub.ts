import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import type { ProjectionChange, ProjectionState } from "../types/wire";
import { queryKeys } from "../queries/keys";
import { buildTimeline, patchTimeline } from "../queries/chatTimeline";
import { itemIdentity, type RunTimeline } from "../domain/timelineModel";
import { createHub } from "./createHub";

// Creates the StreamHub connection. Sets up push event handlers
// that merge projection state and run state into TanStack Query cache.
//
// Push wiring (set up once, not per-component):
//   "ProjectionStateChanged" (streamId, projectionId, state, change) ->
//     full rebuild (change.isFull) replaces the projection's cached state;
//     otherwise applies the change deltas to cached state.
//     A stream runs one projection per id, so state and timeline are keyed by
//     both: a push for one projection never touches another's cache entry.
//
//   RunStateChanged -> removed (run status flows via StreamStatusChanged on RosterHub)
//
// Reconnect:
//   onreconnected -> queryClient.invalidateQueries() (refetch all active)
//   onreconnecting -> connection status (StatusBar reads state)
export function createStreamConnection(
  queryClient: QueryClient,
): HubConnection {
  const connection = createHub("/hubs/stream", queryClient, {
    onReconnecting: () =>
      queryClient.setQueryData(queryKeys.connection(), "Reconnecting"),
  });

  // placeholder: push event handlers
  connection.on(
    "ProjectionStateChanged",
    (
      streamId: string,
      projectionId: string,
      state: ProjectionState,
      change: ProjectionChange,
    ) => {
      if (change.isFull) {
        queryClient.setQueryData(queryKeys.projection(streamId, projectionId), state);
        queryClient.setQueryData(
          queryKeys.timeline(streamId, projectionId),
          buildTimeline(state, projectionId),
        );
      } else {
        queryClient.setQueryData(
          queryKeys.projection(streamId, projectionId),
          (prev: ProjectionState | undefined) => {
            if (!prev) return state;
            return applyProjectionChange(prev, state, change);
          },
        );
        // Derived timeline: patch only the runs named by the delta (O(changed)).
        queryClient.setQueryData(
          queryKeys.timeline(streamId, projectionId),
          (prev: RunTimeline[] | undefined) =>
            patchTimeline(prev, state, change, projectionId),
        );
      }
    },
  );

  return connection;
}

// Apply a ProjectionChange delta to cached state. Value slots carry only
// slot names in the change - the new values come from `state`. Collection
// changes carry the full added/updated items. Updated items are matched on
// itemIdentity (node_id + run_id + loop_id), which uniquely identifies a
// message within a slot.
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

    // Update matched items (match on itemIdentity: node_id + run_id + loop_id)
    for (const updated of collChange.updatedItems) {
      const updatedKey = itemIdentity(updated);
      const idx = items.findIndex((item) => itemIdentity(item) === updatedKey);
      if (idx >= 0) {
        items[idx] = updated;
      }
    }

    next.collectionSlots[collChange.slotName] = items;
  }

  return next;
}
