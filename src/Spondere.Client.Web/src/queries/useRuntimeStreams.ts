import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";

// Global runtime-existence set. The status bar (always mounted) owns the fetch
// of the current snapshot on connect - RosterHub.GetRuntimeStreams - so a
// refresh or reconnect reflects the runtimes already built. Live transitions
// merge in via the RuntimeStateChanged push handler (rosterHub.ts).
// Global scope: a stream's runtime outlives any open viewport, and the roster
// and catalog rows show its indicator whether or not its viewport is open.
export function useRuntimeStreams(): ReadonlySet<string> {
  const { roster } = useHubs();

  const { data } = useQuery<string[]>({
    queryKey: queryKeys.runtimeStreams(),
    queryFn: () => roster.invoke("GetRuntimeStreams"),
  });

  return new Set(data ?? []);
}

// Read-only selector for one stream. Owns no subscription - the status bar
// owner (useRuntimeStreams) fills the cache; rows read it.
export function useHasRuntime(streamId: string): boolean {
  const { data } = useQuery<string[]>({
    queryKey: queryKeys.runtimeStreams(),
    enabled: false,
  });

  return (data ?? []).includes(streamId);
}
