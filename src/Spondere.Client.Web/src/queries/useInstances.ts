import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Instance } from "../types/wire";

// Catalog: all instances via RosterHub.ListInstances. Independent of the roster
// fetch (D-UI-013 catalog surface) - the catalog and roster do not share cache
// entries. A RosterUpdated push of type "Instance" invalidates this query
// (rosterHub.ts).
export function useInstances() {
  const { roster } = useHubs();

  return useQuery<Instance[]>({
    queryKey: queryKeys.instances(),
    queryFn: async () => await roster.invoke("ListInstances"),
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });
}
