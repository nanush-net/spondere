import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Archetype } from "../types/wire";

// Catalog: all archetypes via RosterHub.ListArchetypes. Independent of the
// roster fetch. A RosterUpdated push of type "Archetype" invalidates this
// query (rosterHub.ts).
export function useArchetypes() {
  const { roster } = useHubs();

  return useQuery<Archetype[]>({
    queryKey: queryKeys.archetypes(),
    queryFn: async () => await roster.invoke("ListArchetypes"),
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });
}
