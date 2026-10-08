import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { PoolEntryDto } from "../types/wire";

// Fetches local pool entries via RosterHub.GetPoolEntries. The config form's
// ModelRef dropdown and the admin pool manager both read from here. Pool
// mutations write back the returned entry list (usePoolMutations).
export function usePoolEntries(poolName: string) {
  const { roster } = useHubs();

  return useQuery<PoolEntryDto[]>({
    queryKey: queryKeys.poolEntries(poolName),
    queryFn: async () => await roster.invoke("GetPoolEntries", poolName),
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });
}
