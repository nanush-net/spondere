import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { ToolPolicyDto } from "../types/entities";

// An instance's tool policy, read through the policy hub. The hub answers
// from the client process, which owns the tool policy store.
export function useInstanceToolPolicy(instanceId: string) {
  const { policy } = useHubs();

  return useQuery<ToolPolicyDto[]>({
    queryKey: queryKeys.instanceToolPolicy(instanceId),
    queryFn: async () => await policy.invoke("GetInstanceToolPolicy", instanceId),
  });
}
