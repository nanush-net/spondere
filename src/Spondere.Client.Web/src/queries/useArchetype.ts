import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Archetype } from "../types/entities";

// Fetches an archetype via EntityHub.GetArchetype. The config page reads
// archetype.layout (the config page layout) to render sections and label
// overrides.
//
// An undefined or empty id disables the query: the archetype fetch depends on
// the upstream fetch that names it (usually the instance's archetypeRef), so
// the query idles with no hub call until that id exists. While it waits, the
// pending state is isPending, not isLoading - a disabled query does not fetch.
export function useArchetype(archetypeId: string | undefined) {
  const { entity } = useHubs();

  return useQuery<Archetype | null>({
    queryKey: queryKeys.archetype(archetypeId ?? ""),
    queryFn: async () => await entity.invoke("GetArchetype", archetypeId ?? ""),
    enabled: archetypeId != null && archetypeId.length > 0,
  });
}
