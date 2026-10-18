import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { PoolDescriptorDto, PoolEntryDto } from "../types/wire";

// Pool mutations. Every write invalidates the pool root, so the pools pane, the
// type groups, and every config picker refetch rather than patch - the stores
// stay the single source of truth.
//
// Pool creation is explicit: an entry write never creates the pool it lands in.
// A type with no pool is a configuration issue the surface reports, not a state
// a write resolves on its own.

function usePoolWrite<TPayload, TResult>(
  invoke: (
    roster: ReturnType<typeof useHubs>["roster"],
    payload: TPayload,
  ) => Promise<TResult>,
) {
  const { roster } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (payload: TPayload) => invoke(roster, payload),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.poolsRoot() });
    },
  });
}

// Creates a pool for a type in a scope. The type comes from the pool-eligible
// type list, so a type that gains pool support needs no change here.
export function useCreatePool() {
  return usePoolWrite(
    (roster, params: { typeName: string; scope: string; name: string }) =>
      roster.invoke<PoolDescriptorDto>(
        "CreatePool",
        params.typeName,
        params.scope,
        params.name,
      ),
  );
}

// Renames a pool. The pool id is immutable, so the rename changes the display
// label only and every reference keeps resolving.
export function useRenamePool() {
  return usePoolWrite(
    (roster, params: { poolId: string; name: string }) =>
      roster.invoke("RenamePool", params.poolId, params.name),
  );
}

// Deletes a pool and its entries. References to the deleted entries stop
// resolving, which the config surface reports as a validation issue.
export function useDeletePool() {
  return usePoolWrite((roster, poolId: string) =>
    roster.invoke("DeletePool", poolId),
  );
}

export function useAddPoolEntry() {
  return usePoolWrite(
    (roster, params: { poolId: string; entry: PoolEntryDto }) =>
      roster.invoke<PoolEntryDto>("AddPoolEntry", params.poolId, params.entry),
  );
}


// Replaces an entry, allowing its id to change. One store write backs the whole
// operation, so an edit and a rename take the same path and neither can leave
// the pool short an entry.
export function useUpdatePoolEntry() {
  return usePoolWrite(
    (roster, params: { poolId: string; originalId: string; entry: PoolEntryDto }) =>
      roster.invoke<PoolEntryDto>(
        "RenamePoolEntry",
        params.poolId,
        params.originalId,
        params.entry,
      ),
  );
}

export function useRemovePoolEntry() {
  return usePoolWrite(
    (roster, params: { poolId: string; entryId: string }) =>
      roster.invoke("RemovePoolEntry", params.poolId, params.entryId),
  );
}
