import { useQuery } from "@tanstack/react-query";
import { queryKeys } from "./keys";
import type { ProjectionState } from "../types/projections";

// How far along the tape the pane's live window has read. A tape search uses it as
// the point to catch up from. Reads the same cache entry useEventTape reads and
// never fetches.
export function useEventsTapeTip(
  streamId: string | null,
  projectionId: string,
): number {
  const { data } = useQuery<ProjectionState, Error, number>({
    queryKey: streamId
      ? queryKeys.projection(streamId, projectionId)
      : ["projection", "none"],
    enabled: false,
    select: (state) => state.lastSeq,
  });

  return data ?? 0;
}
