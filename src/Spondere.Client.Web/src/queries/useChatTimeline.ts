import { useQuery } from "@tanstack/react-query";
import { queryKeys } from "./keys";
import type { RunTimeline } from "../domain/timelineModel";

// Chat timeline, maintained in the TanStack cache by the ProjectionStateChanged
// push handler (streamHub.ts): full rebuild on change.isFull, incremental patch
// otherwise (O(changed), not O(all runs)). This hook only reads that cache - it
// never fetches.
//
// SubscribeProjection always emits an initial full change (the engine's own
// activate push, or the service's re-emit when the engine is already active),
// so the cache is populated on viewport open and on refresh.
export function useChatTimeline(
  streamId: string | null,
  projectionId: string,
): RunTimeline[] {
  const { data } = useQuery<RunTimeline[]>({
    queryKey:
      streamId ? queryKeys.timeline(streamId, projectionId) : ["timeline", "none"],
    enabled: false,
  });

  return data ?? [];
}
