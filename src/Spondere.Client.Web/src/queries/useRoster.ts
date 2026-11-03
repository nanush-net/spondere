import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { RosterDto } from "../types/entities";

// Fetches roster data via EntityHub.GetRoster().
// Push invalidation (RosterUpdated) triggers refetch - handled in entityHub.ts.
export function useRoster() {
  const { entity } = useHubs();

  return useQuery<RosterDto>({
    queryKey: queryKeys.roster(),
    queryFn: async () => {
      try {
        return await entity.invoke("GetRoster");
      } catch (err) {
        console.error("GetRoster failed:", err);
        throw err;
      }
    },
  });
}
