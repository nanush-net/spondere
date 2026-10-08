import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Instance, Profile, RosterDto, UpdateProfileResult } from "../types/wire";

// Mutation: RosterHub.UpdateInstanceProfile (instance config path). On success,
// replaces the instance in the roster cache by id. On validation failure the
// result carries issues and the cache is left untouched (issues surface in the
// form). The caller reads result.success to decide whether to keep the draft.
export function useUpdateProfile() {
  const { roster } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (params: { instanceId: string; profile: Profile }) =>
      await roster.invoke<UpdateProfileResult>(
        "UpdateInstanceProfile",
        params.instanceId,
        params.profile,
      ),
    onSuccess: (result) => {
      if (!result.success || !result.instance) return;
      const updated: Instance = result.instance;
      queryClient.setQueryData<RosterDto>(queryKeys.roster(), (old) => {
        if (!old) return old;
        return {
          ...old,
          instances: old.instances.map((i) => (i.id === updated.id ? updated : i)),
        };
      });
    },
  });
}
