import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { StreamConfigDto } from "../types/config";

// Stream config state via StreamHub.GetStreamConfig: base profile + overrides
// + effective profile. staleTime 0 - the effective profile changes on every
// override write, so the pane refetches after a save.
export function useStreamConfig(streamId: string | null) {
  const { stream } = useHubs();

  return useQuery<StreamConfigDto | null>({
    queryKey: streamId ? queryKeys.streamConfig(streamId) : ["stream", "none", "config"],
    queryFn: async () => {
      if (!streamId) return null;
      return await stream.invoke<StreamConfigDto>("GetStreamConfig", streamId);
    },
    enabled: streamId !== null,
    staleTime: 0,
    refetchOnWindowFocus: false,
  });
}

// Mutation: StreamHub.ApplyConfigOverride (stream config path). Writes a
// ConfigChanged event to the stream tape; invalidating the stream config
// query refetches the effective profile. The stream id is a mutation argument
// so one hook instance serves any stream (the pane and the close guard).
export function useApplyConfigOverride() {
  const { stream } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (params: {
      streamId: string;
      key: string;
      oldValue: unknown;
      newValue: unknown;
      source: string;
    }) =>
      await stream.invoke(
        "ApplyConfigOverride",
        params.streamId,
        params.key,
        params.oldValue,
        params.newValue,
        params.source,
      ),
    onSuccess: (_data, params) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.streamConfig(params.streamId) });
      queryClient.invalidateQueries({ queryKey: queryKeys.streamConfigIssues(params.streamId) });
    },
  });
}
