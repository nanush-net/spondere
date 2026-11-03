import { useQuery } from "@tanstack/react-query";
import { queryKeys } from "./keys";
import type { CollectionItem, ProjectionState } from "../types/projections";

// The events projection's items, in tape order. The ProjectionStateChanged push
// handler in streamHub.ts maintains the projection cache entry this reads: a full
// change replaces it, a delta appends the item the event produced. This hook only
// reads that cache - it never fetches.
//
// SubscribeProjection always emits an initial full change, so the cache is
// populated on viewport open and on refresh.
export function useEventTape(
  streamId: string | null,
  projectionId: string,
): CollectionItem[] {
  const { data } = useQuery<ProjectionState, Error, CollectionItem[]>({
    queryKey: streamId
      ? queryKeys.projection(streamId, projectionId)
      : ["projection", "none"],
    enabled: false,
    select: (state) => state.collectionSlots.events ?? [],
  });

  return data ?? [];
}
