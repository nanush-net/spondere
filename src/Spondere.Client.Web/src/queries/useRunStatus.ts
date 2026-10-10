import { useQuery } from "@tanstack/react-query";
import { queryKeys } from "./keys";
import type { ProjectionState } from "../types/wire";
import { readValueSlot } from "../types/fieldAccess";

// Read-only selector for a stream's run status, derived from the projection
// state already in the TanStack cache. Owns no subscription - ViewportContent
// owns the Subscribe/Unsubscribe lifecycle (useProjectionState, D-UI-045).
//
// Needed because components rendered through the FlexLayout factory sit behind
// a memo boundary that does not re-render on prop changes; they read live
// stream data through cache selectors instead (same pattern as useChatTimeline).
export function useRunStatus(streamId: string | null): string | null {
  const { data } = useQuery<ProjectionState | null>({
    queryKey: streamId ? queryKeys.projection(streamId) : ["stream", "none"],
    enabled: false,
    staleTime: Infinity,
  });

  return data ? (readValueSlot(data, "run_status") ?? null) : null;
}
