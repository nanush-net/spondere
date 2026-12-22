import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { queryKeys } from "../queries/keys";
import { invalidateInstanceStreamConfigs } from "../queries/streamConfigCache";
import { createHub } from "./createHub";
import type { RosterDto, Promoted, Instance, EventStream, Project } from "../types/entities";

// Creates the EntityHub connection. Sets up push event handlers
// that merge into TanStack Query cache.
//
// This is the anchor connection: it is the one that owns the connection-state
// cache key, so the status surface has a single writer.
//
// Push wiring (set up once, not per-component):
//   "RosterUpdated" (entityType, entity) ->
//     queryClient.setQueryData(['roster'], append to correct array)
//   "PromotedDeleted" (promotedId) ->
//     queryClient.setQueryData(['roster'], remove promoted entry from array)
//   "StreamDeleted" (streamId) ->
//     queryClient.setQueryData(['roster'], remove stream from array)
//   "InstanceUpdated" (instanceId) -> invalidate the instance and the catalog
//   "InstanceDeleted" (instanceId) -> drop the instance from the catalog cache
//   "ArchetypeUpdated" (archetypeId) -> invalidate the archetype and its config
//   "ArchetypeDeleted" (archetypeId) -> drop the archetype's cache entries
//   "StreamRenamed" (renamed) -> replace the stream entry by id
//   "StreamFolderChanged" (streamId, folder) -> merge the folder into the
//     stream entry's folder
//   "StreamLastEventChanged" (streamId, timestamp) -> merge the time into the
//     stream entry's lastEventDateTime
//   "StreamUnreadChanged" (streamId, unread) -> merge the flag into the
//     stream entry's unread
//
// Reconnect:
//   onreconnected -> queryClient.invalidateQueries() (refetch all active)
//   onreconnecting -> connection status (StatusBar reads connection state)
export function createEntityConnection(
  queryClient: QueryClient,
): HubConnection {
  const connection = createHub("/hubs/entity", queryClient, {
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
            if (old.promoted.some((p) => p.id === (entity as Promoted).id)) return old;
            return { ...old, promoted: [...old.promoted, entity as Promoted] };
          });
          break;
        case "EventStream":
          queryClient.setQueryData<RosterDto>(queryKeys.roster(), (old) => {
            if (!old) return old;
            if (old.streams.some((s) => s.id === (entity as EventStream).id)) return old;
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

  // Folder change: merge the new folder (or null for unfiled) into the stream
  // entry by id. Same merge shape as StreamRenamed.
  connection.on(
    "StreamFolderChanged",
    (streamId: string, folder: string | null) => {
      queryClient.setQueryData<RosterDto>(queryKeys.roster(), (old) => {
        if (!old) return old;
        return {
          ...old,
          streams: old.streams.map((s) =>
            s.id === streamId ? { ...s, folder } : s,
          ),
        };
      });
    },
  );

  // Stream activity: merge the last event time into the stream entry. The time
  // is a field on the entry the roster already holds, so there is no second
  // query key and nothing to invalidate. StreamDeleted drops the entry, so a
  // push for an archived stream finds nothing to merge into.
  connection.on(
    "StreamLastEventChanged",
    (streamId: string, timestamp: string) => {
      queryClient.setQueryData<RosterDto>(queryKeys.roster(), (old) => {
        if (!old) return old;
        return {
          ...old,
          streams: old.streams.map((s) =>
            s.id === streamId ? { ...s, lastEventDateTime: timestamp } : s,
          ),
        };
      });
    },
  );

  // Unread flag: merge the flag into the stream entry by id. Same merge shape
  // as StreamFolderChanged. StreamDeleted drops the entry, so a push for an
  // archived stream finds nothing to merge into.
  connection.on(
    "StreamUnreadChanged",
    (streamId: string, unread: boolean) => {
      queryClient.setQueryData<RosterDto>(queryKeys.roster(), (old) => {
        if (!old) return old;
        return {
          ...old,
          streams: old.streams.map((s) =>
            s.id === streamId ? { ...s, unread } : s,
          ),
        };
      });
    },
  );

  return connection;
}
