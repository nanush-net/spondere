import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";

// Global runtime-existence set. The status bar (always mounted) owns the fetch
// of the current snapshot on connect - RunHub.GetRuntimeStreams - so a
// refresh or reconnect reflects the runtimes already built. Live transitions
// merge in via the RuntimeStateChanged push handler (runHub.ts).
// Global scope: a stream's runtime outlives any open viewport, and the roster
// and catalog rows show its indicator whether or not its viewport is open.
export function useRuntimeStreams(): ReadonlySet<string> {
  const { run } = useHubs();

  const { data } = useQuery<string[]>({
    queryKey: queryKeys.runtimeStreams(),
    queryFn: () => run.invoke("GetRuntimeStreams"),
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

// Global stale-runtime set. Mirrors useRuntimeStreams: the status bar (always
// mounted) owns the fetch of the snapshot on connect - RunHub.GetStaleStreams -
// and the RuntimeStaleChanged push folds new staleness transitions in.
// Global scope, same as the runtime set.
export function useStaleStreams(): ReadonlySet<string> {
  const { run } = useHubs();

  const { data } = useQuery<string[]>({
    queryKey: queryKeys.runtimeStaleStreams(),
    queryFn: () => run.invoke("GetStaleStreams"),
  });

  return new Set(data ?? []);
}

// Read-only selector for one stream. Owns no subscription - the status bar
// owner (useStaleStreams) fills the cache; header reads it.
export function useStaleRuntime(streamId: string): boolean {
  const { data } = useQuery<string[]>({
    queryKey: queryKeys.runtimeStaleStreams(),
    enabled: false,
  });

  return (data ?? []).includes(streamId);
}
