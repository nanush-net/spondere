import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { ConfigIssueDto } from "../types/config";

// Read-only structural validation of an instance's stored profile via
// ConfigHub.ValidateInstanceProfile. Surfaces profile issues (e.g. an
// unconfigured model) in the catalog without saving. Keyed per instance;
// invalidated when the instance changes (see entityHub.ts / useUpdateProfile).
export function useInstanceProfileIssues(instanceId: string) {
  const { config } = useHubs();

  return useQuery<ConfigIssueDto[]>({
    queryKey: queryKeys.instanceProfileIssues(instanceId),
    queryFn: async () => await config.invoke("ValidateInstanceProfile", instanceId),
    enabled: instanceId.length > 0,
  });
}
