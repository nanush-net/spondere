import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Instance } from "../types/wire";

// On-demand instance fetch by ID via RosterHub.GetInstance. Caches per
// instance. Used where a component has an instance ref but not the entity:
// the roster row, the config page (instance mode), the stream config pane.
export function useInstance(instanceId: string) {
  const { roster } = useHubs();

  return useQuery<Instance | null>({
    queryKey: queryKeys.instance(instanceId),
    queryFn: async () => await roster.invoke("GetInstance", instanceId),
    enabled: instanceId.length > 0,
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });
}
