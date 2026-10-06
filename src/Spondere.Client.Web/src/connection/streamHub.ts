import {
  HubConnectionBuilder,
  type HubConnection,
} from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import type { ProjectionState } from "../types/wire";
import { queryKeys } from "../queries/keys";

// Creates the StreamHub connection. Sets up push event handlers
// that merge projection state and run state into TanStack Query cache.
//
// Push wiring (set up once, not per-component):
//   "ProjectionStateChanged" (streamId, state, change) ->
//     queryClient.setQueryData(queryKeys.projection(streamId), state)
//
//   "RunStateChanged" (streamId, status) ->
//     queryClient.setQueryData(queryKeys.runState(streamId), status)
//     (not wired in step 3 - no sender yet)
//
// Reconnect:
//   onreconnected -> queryClient.invalidateQueries() (refetch all active)
//   onreconnecting -> connection status (StatusBar reads state)
export function createStreamConnection(
  queryClient: QueryClient,
): HubConnection {
  const connection = new HubConnectionBuilder()
    .withUrl("/hubs/stream")
    .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
    .build();

  // placeholder: push event handlers
  connection.on(
    "ProjectionStateChanged",
    (streamId: string, state: ProjectionState) => {
      queryClient.setQueryData(queryKeys.projection(streamId), state);
    },
  );

  connection.on("RunStateChanged", (streamId: string, status: string) => {
    // placeholder - step 6 wires this after RunService fires events
    queryClient.setQueryData(queryKeys.runState(streamId), status);
  });

  connection.onreconnecting(() => {
    // placeholder - update connection status
  });

  connection.onreconnected(() => {
    queryClient.invalidateQueries();
  });

  return connection;
}