import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Archetype } from "../types/wire";

// Fetches an archetype via RosterHub.GetArchetype. The config page reads
// archetype.layout (the config page layout, D-UI-033/D-UI-034) to render
// sections and label overrides.
export function useArchetype(archetypeId: string) {
  const { roster } = useHubs();

  return useQuery<Archetype | null>({
    queryKey: queryKeys.archetype(archetypeId),
    queryFn: async () => await roster.invoke("GetArchetype", archetypeId),
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });
}
