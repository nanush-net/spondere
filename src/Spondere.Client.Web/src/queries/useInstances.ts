import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Instance } from "../types/entities";

// Catalog: all instances via EntityHub.ListInstances. Independent of the roster
// fetch (catalog surface) - the catalog and roster do not share cache
// entries. A RosterUpdated push of type "Instance" invalidates this query
// (entityHub.ts).
export function useInstances() {
  const { entity } = useHubs();

  return useQuery<Instance[]>({
    queryKey: queryKeys.instances(),
    queryFn: async () => await entity.invoke("ListInstances"),
  });
}
