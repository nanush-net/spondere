import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Archetype } from "../types/entities";

// Fetches an archetype via EntityHub.GetArchetype. The config page reads
// archetype.layout (the config page layout) to render
// sections and label overrides.
export function useArchetype(archetypeId: string) {
  const { entity } = useHubs();

  return useQuery<Archetype | null>({
    queryKey: queryKeys.archetype(archetypeId),
    queryFn: async () => await entity.invoke("GetArchetype", archetypeId),
  });
}
