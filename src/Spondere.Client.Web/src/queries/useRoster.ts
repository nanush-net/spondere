import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { RosterDto } from "../types/wire";

// Fetches roster data via RosterHub.GetRoster().
// Push invalidation (RosterUpdated) triggers refetch - handled in rosterHub.ts.
export function useRoster() {
  const { roster } = useHubs();

  return useQuery<RosterDto>({
    queryKey: queryKeys.roster(),
    queryFn: async () => {
      try {
        return await roster.invoke("GetRoster");
      } catch (err) {
        console.error("GetRoster failed:", err);
        throw err;
      }
    },
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });
}