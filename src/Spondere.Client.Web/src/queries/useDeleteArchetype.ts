import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { DeleteArchetypeResult } from "../types/entities";

// Mutation: EntityHub.DeleteArchetype. An archetype an instance references is
// not deleted; the result names the instances so the caller can say what to
// remove first. A successful delete invalidates the catalog list and drops the
// archetype's own cache entry.
export function useDeleteArchetype() {
  const { entity } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (archetypeId: string) =>
      await entity.invoke<DeleteArchetypeResult>("DeleteArchetype", archetypeId),
    onSuccess: (result, archetypeId) => {
      if (result.status !== "Deleted") return;
      queryClient.removeQueries({ queryKey: queryKeys.archetype(archetypeId) });
      queryClient.invalidateQueries({ queryKey: queryKeys.archetypes() });
    },
  });
}
