import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { DispatchRule } from "../types/entities";

// An instance's dispatch grants, read through the policy hub. The hub answers
// from the client process, which owns the dispatch policy store.
export function useInstanceDispatchPolicy(instanceId: string) {
  const { policy } = useHubs();

  return useQuery<DispatchRule[]>({
    queryKey: queryKeys.instanceDispatchPolicy(instanceId),
    queryFn: async () => await policy.invoke("GetInstanceDispatchPolicy", instanceId),
  });
}
