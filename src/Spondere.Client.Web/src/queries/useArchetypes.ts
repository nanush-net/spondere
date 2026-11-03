import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Archetype } from "../types/entities";

// Catalog: all archetypes via EntityHub.ListArchetypes. Independent of the
// roster fetch. A RosterUpdated push of type "Archetype" invalidates this
// query (entityHub.ts).
export function useArchetypes() {
  const { entity } = useHubs();

  return useQuery<Archetype[]>({
    queryKey: queryKeys.archetypes(),
    queryFn: async () => await entity.invoke("ListArchetypes"),
  });
}
