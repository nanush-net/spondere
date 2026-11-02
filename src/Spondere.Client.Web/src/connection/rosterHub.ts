import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { queryKeys } from "../queries/keys";
import { invalidateInstanceStreamConfigs } from "../queries/streamConfigCache";
import { createHub } from "./createHub";
import type { RosterDto, Promoted, Instance, EventStream, Project } from "../types/wire";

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
  const connection = createHub("/hubs/roster", queryClient, {
    onReconnecting: () =>
      queryClient.setQueryData(queryKeys.connection(), "Reconnecting"),
    onReconnected: () =>
      queryClient.setQueryData(queryKeys.connection(), "Connected"),
    onClose: () =>
      queryClient.setQueryData(queryKeys.connection(), "Disconnected"),
  });

  connection.on(
    "RosterUpdated",
    (entityType: string, entity: Promoted | Instance | EventStream | Project) => {
      switch (entityType) {
        case "Promoted":
          queryClient.setQueryData<RosterDto>(queryKeys.roster(), (old) => {
            if (!old) return old;
            return { ...old, promoted: [...old.promoted, entity as Promoted] };
          });
          break;
        case "EventStream":
          queryClient.setQueryData<RosterDto>(queryKeys.roster(), (old) => {
            if (!old) return old;
            return { ...old, streams: [...old.streams, entity as EventStream] };
          });
          break;
        case "Instance":
          // Catalog-owned: a new instance appeared. Invalidate the catalog
          // instances query - the roster does not carry instances.
          queryClient.invalidateQueries({ queryKey: queryKeys.instances() });
          break;
        case "Archetype":
          queryClient.invalidateQueries({ queryKey: queryKeys.archetypes() });
          break;
        case "Project":
          // Projects are not roster data, so a created project reaches the
          // projects cache instead of a roster list.
          queryClient.invalidateQueries({ queryKey: queryKeys.projects() });
          break;
      }
    },
  );

  // Un-promote: remove the promoted entry from the roster cache by id. The
  // instance and its streams are untouched.
  connection.on("PromotedDeleted", (promotedId: string) => {
    queryClient.setQueryData<RosterDto>(queryKeys.roster(), (old) => {
      if (!old) return old;
      return {
        ...old,
        promoted: old.promoted.filter((p) => p.id !== promotedId),
      };
    });
  });

  connection.on("StreamDeleted", (streamId: string) => {
    queryClient.setQueryData<RosterDto>(queryKeys.roster(), (old) => {
      if (!old) return old;
      return {
        ...old,
        streams: old.streams.filter((s) => s.id !== streamId),
      };
    });
  });

  // Instance update (e.g. a rename): invalidate that instance's cache entry and
  // the catalog list, so every surface reading the instance name (roster row,
  // catalog row, viewport header, chat) refetches the new name. Also refresh
  // the instance's streams' config queries - the instance profile is their
  // config base, so an open stream config pane must not go stale.
  connection.on("InstanceUpdated", (instanceId: string) => {
    queryClient.invalidateQueries({ queryKey: queryKeys.instance(instanceId) });
    queryClient.invalidateQueries({ queryKey: queryKeys.instances() });
    invalidateInstanceStreamConfigs(queryClient, instanceId);
  });

  // Instance archive: drop it from the catalog cache. Its streams and promoted
  // entries arrive separately via StreamDeleted / PromotedDeleted.
  connection.on("InstanceDeleted", (instanceId: string) => {
    queryClient.invalidateQueries({ queryKey: queryKeys.instances() });
    queryClient.removeQueries({ queryKey: queryKeys.instance(instanceId) });
    queryClient.removeQueries({ queryKey: queryKeys.instanceProfileIssues(instanceId) });
  });

  // Archetype save: invalidate the saved archetype's cache entry, the catalog
  // list, and the derived config surface (the graph changed, so the
  // surface did too). The editor reads from the edit store, not the query, so
  // this never clobbers unsaved edits.
  connection.on("ArchetypeUpdated", (archetypeId: string) => {
    queryClient.invalidateQueries({ queryKey: queryKeys.archetype(archetypeId) });
    queryClient.invalidateQueries({ queryKey: queryKeys.archetypes() });
    queryClient.invalidateQueries({ queryKey: queryKeys.configSurface(archetypeId) });
  });

  // Archetype delete: drop the archetype's cache entries and refetch the catalog
  // list. Another browser may have deleted it, so this is not only the local
  // mutation's echo.
  connection.on("ArchetypeDeleted", (archetypeId: string) => {
    queryClient.removeQueries({ queryKey: queryKeys.archetype(archetypeId) });
    queryClient.removeQueries({ queryKey: queryKeys.configSurface(archetypeId) });
    queryClient.invalidateQueries({ queryKey: queryKeys.archetypes() });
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
  // scope - the roster and status bar show status for streams whose
  // viewport is not open, so it rides the roster hub, not the per-stream hub.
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

  return connection;
}