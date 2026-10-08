import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { PoolEntryDto } from "../types/wire";

// Pool entry mutations (admin panel). Both return the updated entry list,
// which replaces the pool query cache directly (no refetch).
export function useAddPoolEntry(poolName: string) {
  const { roster } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (entry: PoolEntryDto) =>
      await roster.invoke<PoolEntryDto[]>("AddPoolEntry", poolName, entry),
    onSuccess: (entries) => {
      queryClient.setQueryData(queryKeys.poolEntries(poolName), entries);
    },
  });
}

export function useUpdatePoolEntry(poolName: string) {
  const { roster } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (params: { originalId: string; entry: PoolEntryDto }) =>
      await roster.invoke<PoolEntryDto[]>(
        "UpdatePoolEntry",
        poolName,
        params.originalId,
        params.entry,
      ),
    onSuccess: (entries) => {
      queryClient.setQueryData(queryKeys.poolEntries(poolName), entries);
    },
  });
}

export function useRemovePoolEntry(poolName: string) {
  const { roster } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (entryId: string) =>
      await roster.invoke<PoolEntryDto[]>("RemovePoolEntry", poolName, entryId),
    onSuccess: (entries) => {
      queryClient.setQueryData(queryKeys.poolEntries(poolName), entries);
    },
  });
}
