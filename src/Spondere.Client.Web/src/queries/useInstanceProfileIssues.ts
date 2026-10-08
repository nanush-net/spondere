import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { ConfigIssueDto } from "../types/wire";

// Read-only structural validation of an instance's stored profile via
// RosterHub.ValidateInstanceProfile. Surfaces profile issues (e.g. an
// unconfigured model) in the catalog without saving. Keyed per instance;
// invalidated when the instance changes (see rosterHub.ts / useUpdateProfile).
export function useInstanceProfileIssues(instanceId: string) {
  const { roster } = useHubs();

  return useQuery<ConfigIssueDto[]>({
    queryKey: queryKeys.instanceProfileIssues(instanceId),
    queryFn: async () => await roster.invoke("ValidateInstanceProfile", instanceId),
    enabled: instanceId.length > 0,
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });
}
