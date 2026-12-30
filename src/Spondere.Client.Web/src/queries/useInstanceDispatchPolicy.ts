import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { DispatchPolicyDto } from "../types/entities";

// An instance's dispatch grants, read through the policy hub. The hub answers
// from the client process, which owns the dispatch policy store, and marks each
// grant with whether this client can resolve the target instance.
export function useInstanceDispatchPolicy(instanceId: string) {
  const { policy } = useHubs();

  return useQuery<DispatchPolicyDto[]>({
    queryKey: queryKeys.instanceDispatchPolicy(instanceId),
    queryFn: async () => await policy.invoke("GetInstanceDispatchPolicy", instanceId),
  });
}
