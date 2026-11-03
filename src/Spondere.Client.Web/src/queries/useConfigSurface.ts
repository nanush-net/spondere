import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { ConfigSurface } from "../types/config";

// Fetches the config surface for an archetype via ConfigHub.GetConfigSurface.
// The surface is derived from the graph + type registry on the client process
// - it is not stored, so it is refetched, not pushed.
export function useConfigSurface(archetypeId: string) {
  const { config } = useHubs();

  return useQuery<ConfigSurface>({
    queryKey: queryKeys.configSurface(archetypeId),
    queryFn: async () => await config.invoke("GetConfigSurface", archetypeId),
  });
}
