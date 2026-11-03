import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Instance } from "../types/entities";

// Mutation: EntityHub.CreateInstance. The instance starts with an empty profile
// - the user configures it before running. Invalidates the catalog list so the
// new instance appears without a manual refresh.
export function useCreateInstance() {
  const { entity } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async ({ archetypeId, name }: { archetypeId: string; name: string }) =>
      await entity.invoke<Instance>("CreateInstance", archetypeId, { values: {} }, name),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.instances() });
    },
  });
}
