import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import { useEditorStore } from "../store/editorStore";
import type { Archetype } from "../types/wire";

// Mutation: RosterHub.UpdateArchetype. Builds the entity from the open editor
// document and saves it. Save does not validate (D-GE-030) - graphHash stays
// empty; validationHash carries the editor's last-validated hash (empty when
// unvalidated or edited since). On success the saved archetype is marked clean
// and its caches invalidated. Always an update - the entity exists before the
// editor opens (D-UI-028).
export function useSaveArchetype() {
  const { roster } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (editorKey: string) => {
      const doc = useEditorStore.getState().editors[editorKey];
      if (!doc) throw new Error(`No open editor for ${editorKey}`);

      const archetype: Archetype = {
        id: editorKey,
        name: doc.name,
        graph: { nodes: doc.nodes, edges: doc.edges, graphHash: "" },
        layout: doc.layout,
        // Persist the validated hash when the graph is unchanged since the last
        // validation (any edit clears it), so a validated badge survives reload.
        // Empty when unvalidated/stale - the load-time check revalidates then.
        validationHash: doc.lastValidatedHash ?? "",
      };

      return await roster.invoke<Archetype>("UpdateArchetype", archetype);
    },
    onSuccess: (archetype) => {
      useEditorStore.getState().markSaved(archetype.id);
      queryClient.invalidateQueries({ queryKey: queryKeys.archetype(archetype.id) });
      queryClient.invalidateQueries({ queryKey: queryKeys.archetypes() });
      // The config surface is derived from the graph (D-CS-049) - a graph
      // change (e.g. a new node) changes it, so refetch it for any open config
      // page. Without this the page keeps the pre-save surface.
      queryClient.invalidateQueries({ queryKey: queryKeys.configSurface(archetype.id) });
    },
  });
}
