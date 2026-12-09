import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import type { ProjectionChange, ProjectionState } from "../types/projections";
import { queryKeys } from "../queries/keys";
import { buildTimeline, patchTimeline } from "../queries/chatTimeline";
import { seqOf, type RunTimeline } from "../domain/timelineModel";
import { createHub } from "./createHub";

// Creates the StreamHub connection. Sets up push event handlers
// that merge projection state and run state into TanStack Query cache.
//
// Push wiring (set up once, not per-component):
//   "ProjectionStateChanged" (streamId, projectionId, state, change) ->
//     a full change carries the whole state and replaces the projection's
//     cached state; a delta carries only what changed and is applied on top of
//     the cached state. A stream runs one projection per id, so state and
//     timeline are keyed by both: a push for one projection never touches
//     another's cache entry.
//
//   Run status and runtime state do not ride this connection: they flow via
//   StreamStatusChanged and RuntimeStateChanged on RunHub.
export function createStreamConnection(
  queryClient: QueryClient,
): HubConnection {
  const connection = createHub("/hubs/stream", queryClient);

  connection.on(
    "ProjectionStateChanged",
    (
      streamId: string,
      projectionId: string,
      state: ProjectionState | null,
      change: ProjectionChange,
    ) => {
      if (change.isFull && state !== null) {
        queryClient.setQueryData(queryKeys.projection(streamId, projectionId), state);
        queryClient.setQueryData(
          queryKeys.timeline(streamId, projectionId),
          buildTimeline(state, projectionId),
        );
        return;
      }

      // A delta applies to state the cache already holds. With no cached state
      // there is nothing to apply it to: the subscribe response or a refetch
      // supplies the full state, so the push is dropped rather than cached as null.
      const projectionKey = queryKeys.projection(streamId, projectionId);
      const prevState = queryClient.getQueryData<ProjectionState>(projectionKey);
      if (!prevState) return;

      // A delta that predates the cached state is stale: it was buffered across a
      // disconnect and arrives after the reconnect refetch replaced the cache. Applying
      // it would overwrite newer state with older data. A larger jump is not stale
      // though - coalescing collapses many events into one delta, so only a lower
      // sequence number proves the push is behind the cache.
      if (change.lastSeq < prevState.lastSeq) return;

      const nextState = applyProjectionChange(prevState, change);
      queryClient.setQueryData(projectionKey, nextState);

      // Derived timeline: patch only the runs named by the delta (O(changed)).
      // A cold timeline cache is rebuilt from the state just applied, so the
      // chat pane recovers on the next delta instead of staying blank until
      // the next full push.
      const timelineKey = queryKeys.timeline(streamId, projectionId);
      const prevTimeline = queryClient.getQueryData<RunTimeline[]>(timelineKey);
      if (!prevTimeline) {
        queryClient.setQueryData(timelineKey, buildTimeline(nextState, projectionId));
        return;
      }

      queryClient.setQueryData(timelineKey, patchTimeline(prevTimeline, change, projectionId));
    },
  );

  return connection;
}

// Apply a ProjectionChange delta to cached state. Every value comes from the
// change: a value slot carries its new value, and the change carries the
// state's last sequence number. Collection changes carry the full added,
// updated, and removed items. Updated and removed items are matched on their
// seq, which uniquely identifies an item within a slot. Unchanged items keep
// their reference, so the components rendering them do not re-render.
function applyProjectionChange(
  prev: ProjectionState,
  change: ProjectionChange,
): ProjectionState {
  const next: ProjectionState = {
    valueSlots: { ...prev.valueSlots },
    collectionSlots: { ...prev.collectionSlots },
    lastSeq: change.lastSeq,
  };

  for (const slot of change.changedValueSlots) {
    next.valueSlots[slot.slotName] = slot.value;
  }

  // Apply collection changes
  for (const collChange of change.changedCollectionSlots) {
    const existing = prev.collectionSlots[collChange.slotName] ?? [];
    const items = [...existing];

    // Append added items
    for (const added of collChange.addedItems) {
      items.push(added);
    }

    // Update matched items (match on slot + seq)
    for (const updated of collChange.updatedItems) {
      const updatedKey = seqOf(updated);
      const idx = items.findIndex((item) => seqOf(item) === updatedKey);
      if (idx >= 0) {
        items[idx] = updated;
      }
    }

    // Remove the items the server's window dropped, so the cached state keeps
    // the same window the server holds instead of growing past it. Removal runs
    // last: an item appended and trimmed away within one delta ends up gone.
    for (const removed of collChange.removedItems) {
      const removedKey = seqOf(removed);
      const idx = items.findIndex((item) => seqOf(item) === removedKey);
      if (idx >= 0) {
        items.splice(idx, 1);
      }
    }

    next.collectionSlots[collChange.slotName] = items;
  }

  return next;
}
