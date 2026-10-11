import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Archetype } from "../types/wire";

// Mutation: RosterHub.CreateArchetype. The client process mints the entity ID
// and creates the empty archetype (D-UI-028); the browser receives the created
// entity and opens its editor with the real ID. Invalidates the catalog list so
// the new archetype appears.
export function useCreateArchetype() {
  const { roster } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (name: string) =>
      await roster.invoke<Archetype>("CreateArchetype", name),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.archetypes() });
    },
  });
}
