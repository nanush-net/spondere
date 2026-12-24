import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { SharedEntityKind } from "../types/entities";
import type { Archetype, Instance } from "../types/entities";
import type { HubResult } from "../types/admin";

// The sharing operations. They go through the EntityHub, which carries the
// server's refusal back in the result: a refusal is an expected outcome here
// (a local-pool reference blocks publishing a private instance), not a defect.
// Publish and archive raise events the catalog lists listen for, so they do
// not touch the query cache; copying with the archetype does, which is why
// that hook refreshes the archetypes list itself.

// Archives a shared entity. Admin-only; the server re-checks the caller's role.
export interface ArchiveSharedInput {
  kind: SharedEntityKind;
  id: string;
}

// Copies a shared instance into the caller's private store. When copyArchetype
// is set, the referenced archetype is copied too and the copy points at it;
// otherwise the copy keeps referencing the shared archetype.
export interface CopyInstanceToPrivateInput {
  instanceId: string;
  copyArchetype: boolean;
}

// Publishes a private instance to the shared store. Refused with the server's
// message when the instance's profile references client-scope pool entries.
export function usePublishInstance() {
  const { entity } = useHubs();

  return useMutation<HubResult<Instance>, Error, string>({
    mutationFn: (instanceId) => entity.invoke<HubResult<Instance>>("PublishInstance", instanceId),
  });
}

// Publishes a private archetype to the shared store.
export function usePublishArchetype() {
  const { entity } = useHubs();

  return useMutation<HubResult<Archetype>, Error, string>({
    mutationFn: (archetypeId) => entity.invoke<HubResult<Archetype>>("PublishArchetype", archetypeId),
  });
}

// Copies a shared instance into the caller's private store. When the
// archetype is copied too, the client raises an instance event but the
// archetypes list hears nothing, so refresh it here.
export function useCopyInstanceToPrivate() {
  const { entity } = useHubs();
  const queryClient = useQueryClient();

  return useMutation<HubResult<Instance>, Error, CopyInstanceToPrivateInput>({
    mutationFn: ({ instanceId, copyArchetype }) =>
      entity.invoke<HubResult<Instance>>("CopyInstanceToPrivate", instanceId, copyArchetype),
    onSuccess: (result, variables) => {
      if (result.ok && variables.copyArchetype) {
        void queryClient.invalidateQueries({ queryKey: queryKeys.archetypes() });
      }
    },
  });
}

// Copies a shared archetype into the caller's private store.
export function useCopyArchetypeToPrivate() {
  const { entity } = useHubs();

  return useMutation<HubResult<Archetype>, Error, string>({
    mutationFn: (archetypeId) => entity.invoke<HubResult<Archetype>>("CopyArchetypeToPrivate", archetypeId),
  });
}

// Archives a shared entity into the shared archive mirror. Admin-only.
export function useArchiveShared() {
  const { entity } = useHubs();

  return useMutation<HubResult<boolean>, Error, ArchiveSharedInput>({
    mutationFn: ({ kind, id }) => entity.invoke<HubResult<boolean>>("ArchiveShared", kind, id),
  });
}
