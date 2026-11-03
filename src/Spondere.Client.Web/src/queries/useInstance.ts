import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Instance } from "../types/entities";

// On-demand instance fetch by ID via EntityHub.GetInstance. Caches per
// instance. Used where a component has an instance ref but not the entity:
// the roster row, the instance config page, the stream config pane.
export function useInstance(instanceId: string) {
  const { entity } = useHubs();

  return useQuery<Instance | null>({
    queryKey: queryKeys.instance(instanceId),
    queryFn: async () => await entity.invoke("GetInstance", instanceId),
    enabled: instanceId.length > 0,
  });
}
