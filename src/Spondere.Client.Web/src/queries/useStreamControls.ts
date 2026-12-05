import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { ProjectionControlDto } from "../types/projections";

// The controls the stream's viewport renders. The kind on each entry is the
// bound trigger's kind, resolved by the client process: a control bound to a
// compound trigger arrives as multimodal-input. The browser renders controls
// by kind and never reads the binding.
export function useStreamControls(streamId: string | null) {
  const { stream } = useHubs();

  return useQuery<ProjectionControlDto[]>({
    queryKey: streamId ? queryKeys.streamControls(streamId) : ["stream", "none", "controls"],
    queryFn: async () => {
      if (!streamId) return [];
      return await stream.invoke<ProjectionControlDto[]>("GetControls", streamId);
    },
    enabled: streamId !== null,
  });
}
