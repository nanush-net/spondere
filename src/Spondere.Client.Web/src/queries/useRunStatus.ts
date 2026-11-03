import { useQuery } from "@tanstack/react-query";
import { queryKeys } from "./keys";
import type { ProjectionState } from "../types/projections";
import { readValueSlot } from "../types/fieldAccess";

// Read-only selector for a projection's run status, derived from the projection
// state already in the TanStack cache. Owns no subscription - ViewportContent
// owns the Subscribe/Unsubscribe lifecycle (useProjectionState).
//
// Needed because components rendered through the FlexLayout factory sit behind
// a memo boundary that does not re-render on prop changes; they read live
// stream data through cache selectors instead (same pattern as useChatTimeline).
export function useRunStatus(
  streamId: string | null,
  projectionId: string,
): string | null {
  const { data } = useQuery<ProjectionState | null>({
    queryKey:
      streamId ? queryKeys.projection(streamId, projectionId) : ["stream", "none"],
    enabled: false,
  });

  return data ? (readValueSlot(data, "run_status") ?? null) : null;
}
