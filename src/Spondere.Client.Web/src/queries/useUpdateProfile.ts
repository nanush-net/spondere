import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import { invalidateInstanceStreamConfigs } from "./streamConfigCache";
import type { Instance, Profile } from "../types/entities";
import type { UpdateProfileResult } from "../types/config";

// Mutation: ConfigHub.UpdateInstanceProfile (instance config path). The profile
// is saved whether or not it validates, so a non-null instance means
// the write happened: replace it in its per-instance cache, invalidate the
// catalog instances query (updated metadata), and invalidate the profile-issues
// query (which now reflects the stored profile, valid or not). The result's
// issues surface in the form. A null instance means nothing was saved (the
// instance or archetype could not be resolved).
export function useUpdateProfile() {
  const { config } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (params: { instanceId: string; profile: Profile }) =>
      await config.invoke<UpdateProfileResult>(
        "UpdateInstanceProfile",
        params.instanceId,
        params.profile,
      ),
    onSuccess: (result) => {
      if (!result.instance) return;
      const updated: Instance = result.instance;
      queryClient.setQueryData<Instance>(queryKeys.instance(updated.id), updated);
      queryClient.invalidateQueries({ queryKey: queryKeys.instances() });
      queryClient.invalidateQueries({ queryKey: queryKeys.instanceProfileIssues(updated.id) });
      // The instance profile is a stream's config base: refresh the open stream
      // config panes and their validity warnings for this instance's streams.
      invalidateInstanceStreamConfigs(queryClient, updated.id);
    },
  });
}
