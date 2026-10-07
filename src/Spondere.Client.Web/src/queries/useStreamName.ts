import { useQuery } from "@tanstack/react-query";
import { queryKeys } from "./keys";
import type { RosterDto } from "../types/wire";

// Live stream name from the roster cache. The tab-config snapshot passed to the
// viewport goes stale after a rename; the roster entry is the source of truth
// (replaced by the StreamRenamed push). Falls back to the given name until the
// roster has loaded. Read-only selector - owns no subscription.
export function useStreamName(streamId: string, fallback: string): string {
  const { data } = useQuery<RosterDto>({
    queryKey: queryKeys.roster(),
    enabled: false,
    staleTime: Infinity,
  });

  return data?.streams.find((s) => s.id === streamId)?.name ?? fallback;
}
