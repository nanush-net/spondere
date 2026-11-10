import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Instance } from "../types/entities";

// On-demand instance fetch by ID via EntityHub.GetInstance. Caches per
// instance. Used where a component has an instance ref but not the entity:
// the roster row, the instance config page, the stream config pane.
//
// An undefined or empty id disables the query: callers resolve the id from an
// upstream surface (the roster, the stream), so the query idles with no hub
// call until the id exists. While it waits, the pending state is isPending,
// not isLoading - a disabled query does not fetch.
export function useInstance(instanceId: string | undefined) {
  const { entity } = useHubs();

  return useQuery<Instance | null>({
    queryKey: queryKeys.instance(instanceId ?? ""),
    queryFn: async () => await entity.invoke("GetInstance", instanceId ?? ""),
    enabled: instanceId != null && instanceId.length > 0,
  });
}
