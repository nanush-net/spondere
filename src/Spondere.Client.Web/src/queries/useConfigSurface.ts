import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { ConfigSurface } from "../types/wire";

// Fetches the config surface for an archetype via RosterHub.GetConfigSurface.
// The surface is derived from the graph + type registry on the client process
// (D-CS-049) - it is not stored, so it is refetched, not pushed.
export function useConfigSurface(archetypeId: string) {
  const { roster } = useHubs();

  return useQuery<ConfigSurface>({
    queryKey: queryKeys.configSurface(archetypeId),
    queryFn: async () => await roster.invoke("GetConfigSurface", archetypeId),
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });
}
