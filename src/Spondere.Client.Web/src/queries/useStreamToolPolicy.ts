import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { ToolPolicyDto } from "../types/entities";

// A stream's effective tool policy, read through the policy hub. The hub answers
// from the client process, which owns the tool policy store and the stream tape.
export function useStreamToolPolicy(streamId: string) {
  const { policy } = useHubs();

  return useQuery<ToolPolicyDto[]>({
    queryKey: queryKeys.streamToolPolicy(streamId),
    queryFn: async () => await policy.invoke("GetStreamToolPolicy", streamId),
  });
}
