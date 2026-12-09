import { useEffect } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import { buildTimeline } from "./chatTimeline";
import type { ProjectionState } from "../types/projections";

// On mount / enabled: invokes StreamHub.SubscribeProjection(streamId).
// Server joins group, activates the stream's projections, and returns their
// initial state keyed by projection id.
// Push merges (ProjectionStateChanged) update cache via setQueryData
// in streamHub.ts, one cache entry per projection.
// On unmount / disabled: invokes UnsubscribeProjection(streamId).
//
// A stream runs several projections, so the result is a map and a missing entry
// means that projection has no state yet - not that the stream has none.
export function useProjectionState(streamId: string | null) {
  const { stream } = useHubs();
  const queryClient = useQueryClient();

  useEffect(() => {
    if (!streamId) return;
    return () => {
      void stream.invoke("UnsubscribeProjection", streamId);
    };
  }, [stream, streamId]);

  const query = useQuery<Record<string, ProjectionState> | null>({
    queryKey: streamId ? queryKeys.projections(streamId) : ["stream", "none"],
    queryFn: async () => {
      if (!streamId) return null;
      return await stream.invoke<Record<string, ProjectionState> | null>(
        "SubscribeProjection",
        streamId,
      );
    },
    enabled: streamId !== null,
    staleTime: 0,
    refetchOnWindowFocus: false,
  });

  // The subscribe result carries every projection at once; the readers are
  // keyed per projection. Seed each one so a projection read before its first
  // push already has its state, and both paths write the same cache entries.
  // The chat timeline is derived from the same state, so it is seeded here too:
  // the push handler is not the only path that may need to rebuild it.
  useEffect(() => {
    if (!streamId || !query.data) return;
    for (const [projectionId, state] of Object.entries(query.data)) {
      queryClient.setQueryData(queryKeys.projection(streamId, projectionId), state);
      queryClient.setQueryData(
        queryKeys.timeline(streamId, projectionId),
        buildTimeline(state, projectionId),
      );
    }
  }, [streamId, query.data, queryClient]);

  return query;
}
