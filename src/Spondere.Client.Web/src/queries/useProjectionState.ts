import { useEffect } from "react";
import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { ProjectionState } from "../types/wire";

// On mount / enabled: invokes StreamHub.SubscribeProjection(streamId).
// Server joins group, activates engine, returns initial state.
// Push merges (ProjectionStateChanged) update cache via setQueryData
// in streamHub.ts.
// On unmount / disabled: invokes UnsubscribeProjection(streamId).
export function useProjectionState(streamId: string | null) {
  const { stream } = useHubs();

  useEffect(() => {
    if (!streamId) return;
    return () => {
      void stream.invoke("UnsubscribeProjection", streamId);
    };
  }, [stream, streamId]);

  return useQuery<ProjectionState | null>({
    queryKey: streamId ? queryKeys.projection(streamId) : ["stream", "none"],
    queryFn: async () => {
      if (!streamId) return null;
      return await stream.invoke("SubscribeProjection", streamId);
    },
    enabled: streamId !== null,
    staleTime: 0,
    refetchOnWindowFocus: false,
  });
}
