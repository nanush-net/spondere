import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Archetype } from "../types/entities";

// Mutation: EntityHub.CreateArchetype. The client process mints the entity ID
// and creates the empty archetype; the browser receives the created
// entity and opens its editor with the real ID. Invalidates the catalog list so
// the new archetype appears.
export function useCreateArchetype() {
  const { entity } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (name: string) =>
      await entity.invoke<Archetype>("CreateArchetype", name),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.archetypes() });
    },
  });
}
