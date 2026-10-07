import {
  HubConnectionBuilder,
  type HubConnection,
} from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { queryKeys } from "../queries/keys";
import type { RosterDto, Promoted, Instance, EventStream } from "../types/wire";

// Creates the RosterHub connection. Sets up push event handlers
// that merge into TanStack Query cache. Returns the started connection.
//
// Push wiring (set up once, not per-component):
//   "RosterUpdated" (entityType, entity) ->
//     queryClient.setQueryData(['roster'], append to correct array)
//   "StreamDeleted" (streamId) ->
//     queryClient.setQueryData(['roster'], remove stream from array)
//
// Reconnect:
//   onreconnected -> queryClient.invalidateQueries() (refetch all active)
//   onreconnecting -> connection status (StatusBar reads connection state)
export function createRosterConnection(
  queryClient: QueryClient,
): HubConnection {
  const connection = new HubConnectionBuilder()
    .withUrl("/hubs/roster")
    .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
    .build();

  connection.on(
    "RosterUpdated",
    (entityType: string, entity: Promoted | Instance | EventStream) => {
      queryClient.setQueryData<RosterDto>(queryKeys.roster(), (old) => {
        if (!old) return old;
        switch (entityType) {
          case "Promoted":
            return { ...old, promoted: [...old.promoted, entity as Promoted] };
          case "Instance":
            return { ...old, instances: [...old.instances, entity as Instance] };
          case "EventStream":
            return { ...old, streams: [...old.streams, entity as EventStream] };
          default:
            return old;
        }
      });
    },
  );

  connection.on("StreamDeleted", (streamId: string) => {
    queryClient.setQueryData<RosterDto>(queryKeys.roster(), (old) => {
      if (!old) return old;
      return {
        ...old,
        streams: old.streams.filter((s) => s.id !== streamId),
      };
    });
  });

  // Rename: replace the single stream entry by id. Delta update, not a
  // refetch - same pattern as create (RosterUpdated) and delete (StreamDeleted).
  connection.on("StreamRenamed", (renamed: EventStream) => {
    queryClient.setQueryData<RosterDto>(queryKeys.roster(), (old) => {
      if (!old) return old;
      return {
        ...old,
        streams: old.streams.map((s) => (s.id === renamed.id ? renamed : s)),
      };
    });
  });

  // Run lifecycle: merge the stream's status into the global status map. Global
  // scope (D-UI-045) - the roster and status bar show status for streams whose
  // viewport is not open, so it rides the roster hub, not the per-stream hub.
  connection.on("StreamStatusChanged", (streamId: string, status: string) => {
    queryClient.setQueryData<Record<string, string>>(
      queryKeys.streamStatuses(),
      (old) => ({ ...(old ?? {}), [streamId]: status }),
    );
  });

  connection.onreconnecting(() => {
    queryClient.setQueryData(queryKeys.connection(), "Reconnecting");
  });

  connection.onreconnected(() => {
    queryClient.setQueryData(queryKeys.connection(), "Connected");
    queryClient.invalidateQueries();
  });

  connection.onclose(() => {
    queryClient.setQueryData(queryKeys.connection(), "Disconnected");
  });

  return connection;
}