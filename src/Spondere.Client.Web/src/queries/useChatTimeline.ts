import { useQuery } from "@tanstack/react-query";
import { queryKeys } from "./keys";
import type { RunTimeline } from "../domain/timelineModel";

// Chat timeline, maintained in the TanStack cache by the ProjectionStateChanged
// push handler (streamHub.ts): full rebuild on change.isFull, incremental patch
// otherwise (O(changed), not O(all runs)). This hook only reads that cache - it
// never fetches. The entry is kept indefinitely: it is derived from projection
// state and must survive the pane being unmounted, or deltas have nothing to
// patch against.
//
// SubscribeProjection seeds the timeline from its response, so the cache is
// populated on viewport open and on refresh even without waiting for the push.
export function useChatTimeline(
  streamId: string | null,
  projectionId: string,
): RunTimeline[] {
  const { data } = useQuery<RunTimeline[]>({
    queryKey:
      streamId ? queryKeys.timeline(streamId, projectionId) : ["timeline", "none"],
    enabled: false,
    gcTime: Infinity,
  });

  return data ?? [];
}
