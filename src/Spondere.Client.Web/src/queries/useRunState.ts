import { useQuery } from "@tanstack/react-query";
import { queryKeys } from "./keys";

// Run state query. Step 3: fetch-only (StartRun returns result).
// Step 6: push updates via RunStateChanged merge into cache.
export function useRunState(streamId: string | null) {
  return useQuery({
    queryKey: streamId ? queryKeys.runState(streamId) : ["stream", "none"],
    queryFn: async () => {
      if (!streamId) return null;
      // placeholder - step 6 wires actual run state fetching
      return null;
    },
    enabled: streamId !== null,
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });
}