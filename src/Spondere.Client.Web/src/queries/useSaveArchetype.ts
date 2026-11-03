import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import { useEditorStore } from "../store/editorStore";
import { buildArchetype } from "../lib/buildArchetype";
import type { Archetype } from "../types/entities";

// Mutation: EntityHub.UpdateArchetype. Builds the entity from the open editor
// document and saves it. Save does not validate - graphHash stays
// empty; validationHash carries the editor's last-validated hash (empty when
// unvalidated or edited since). On success the saved archetype is marked clean
// and its caches invalidated. Always an update - the entity exists before the
// editor opens.
export function useSaveArchetype() {
  const { entity } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (editorKey: string) => {
      const doc = useEditorStore.getState().editors[editorKey];
      if (!doc) throw new Error(`No open editor for ${editorKey}`);

      // The validated hash persists when the graph is unchanged since the last
      // validation (any edit clears it), so a validated badge survives reload.
      // Empty when unvalidated/stale - the load-time check revalidates then.
      return await entity.invoke<Archetype>("UpdateArchetype", buildArchetype(editorKey, doc));
    },
    onSuccess: (archetype) => {
      useEditorStore.getState().markSaved(archetype.id);
      queryClient.invalidateQueries({ queryKey: queryKeys.archetype(archetype.id) });
      queryClient.invalidateQueries({ queryKey: queryKeys.archetypes() });
      // The config surface is derived from the graph - a graph
      // change (e.g. a new node) changes it, so refetch it for any open config
      // page. Without this the page keeps the pre-save surface.
      queryClient.invalidateQueries({ queryKey: queryKeys.configSurface(archetype.id) });
    },
  });
}
