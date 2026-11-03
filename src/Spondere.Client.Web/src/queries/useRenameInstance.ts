import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Instance } from "../types/entities";

// Mutation: EntityHub.RenameInstance. Read-modify-writes the instance's Name,
// preserving every other field. On success the renamed instance replaces its
// cache entry and the catalog list is invalidated; the InstanceUpdated push
// then refreshes every other surface (roster row, viewport header, chat). A
// null result means the instance no longer exists (a concurrent archive).
export function useRenameInstance() {
  const { entity } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (params: { instanceId: string; name: string }) =>
      await entity.invoke<Instance | null>("RenameInstance", params.instanceId, params.name),
    onSuccess: (instance, params) => {
      if (!instance) return;
      queryClient.setQueryData<Instance>(queryKeys.instance(params.instanceId), instance);
      queryClient.invalidateQueries({ queryKey: queryKeys.instances() });
    },
  });
}
