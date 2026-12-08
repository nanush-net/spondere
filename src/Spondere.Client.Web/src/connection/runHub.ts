import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { queryKeys } from "../queries/keys";
import { createHub } from "./createHub";

// Creates the RunHub connection. Sets up the push event handlers that merge run
// and runtime state into TanStack Query cache.
//
// Push wiring (set up once, not per-component):
//   "StreamStatusChanged" (streamId, status) ->
//     merge the status into the global status map
//   "RuntimeStateChanged" (streamId, exists) ->
//     add or drop the stream in the global runtime set
//   "RuntimeStaleChanged" (streamId, stale) ->
//     add or drop the stream in the global stale-runtime set
export function createRunConnection(queryClient: QueryClient): HubConnection {
  const connection = createHub("/hubs/run", queryClient);

  // Run lifecycle: merge the stream's status into the global status map. Global
  // scope - the roster and status bar show status for streams whose
  // viewport is not open.
  connection.on("StreamStatusChanged", (streamId: string, status: string) => {
    queryClient.setQueryData<Record<string, string>>(
      queryKeys.streamStatuses(),
      (old) => ({ ...(old ?? {}), [streamId]: status }),
    );
  });

  // Runtime lifecycle: add or drop the stream in the global runtime set. Global
  // scope, same as run status - a stream's runtime exists whether or not its
  // viewport is open.
  connection.on("RuntimeStateChanged", (streamId: string, exists: boolean) => {
    queryClient.setQueryData<string[]>(queryKeys.runtimeStreams(), (old) => {
      const current = old ?? [];
      if (exists) {
        return current.includes(streamId) ? current : [...current, streamId];
      }
      return current.filter((id) => id !== streamId);
    });
  });

  // Runtime staleness: the archetype the runtime was built from changed. A
  // stale stream leaves the set when its runtime is rebuilt or released.
  connection.on("RuntimeStaleChanged", (streamId: string, stale: boolean) => {
    queryClient.setQueryData<string[]>(queryKeys.runtimeStaleStreams(), (old) => {
      const current = old ?? [];
      if (stale) {
        return current.includes(streamId) ? current : [...current, streamId];
      }
      return current.filter((id) => id !== streamId);
    });
  });

  return connection;
}
