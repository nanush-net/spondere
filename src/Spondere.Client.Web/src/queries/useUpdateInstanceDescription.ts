import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Instance } from "../types/entities";

// Mutation: EntityHub.UpdateInstanceDescription. Read-modify-writes the
// instance's Description, preserving every other field. On success the updated
// instance replaces its cache entry and the catalog list is invalidated; the
// InstanceUpdated push then refreshes every other surface.
export function useUpdateInstanceDescription() {
  const { entity } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (params: { instanceId: string; description: string | null }) =>
      await entity.invoke<Instance | null>(
        "UpdateInstanceDescription",
        params.instanceId,
        params.description,
      ),
    onSuccess: (instance, params) => {
      if (!instance) return;
      queryClient.setQueryData<Instance>(queryKeys.instance(params.instanceId), instance);
      queryClient.invalidateQueries({ queryKey: queryKeys.instances() });
    },
  });
}
