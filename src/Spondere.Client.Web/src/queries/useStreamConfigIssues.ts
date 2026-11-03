import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { ConfigIssueDto } from "../types/config";

// Read-only structural validation of a stream's effective profile via
// StreamHub.ValidateStreamConfig. Surfaces config issues (e.g. an unconfigured
// model) in the stream header, mirroring the catalog's instance-row indicator.
// Keyed per stream; refetched when the stream's config changes (see
// useApplyConfigOverride) or the instance profile changes (see
// invalidateInstanceStreamConfigs).
export function useStreamConfigIssues(streamId: string) {
  const { stream } = useHubs();

  return useQuery<ConfigIssueDto[]>({
    queryKey: queryKeys.streamConfigIssues(streamId),
    queryFn: async () => await stream.invoke("ValidateStreamConfig", streamId),
    enabled: streamId.length > 0,
  });
}
