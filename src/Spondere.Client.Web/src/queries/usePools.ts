import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type {
  PoolDescriptorDto,
  PoolEntryDto,
  PoolEntryFieldDto,
  PoolTypeSummaryDto,
} from "../types/wire";

// Pool reads. A type can own several pools across both scopes, so every read
// resolves the type's pools first and then reads each pool's entries - the
// same merge the config resolver performs. Entry counts come from those reads
// rather than from the descriptor, so a count is never a second source of truth.

// One pool with its entries. The entry list is what the picker groups and what
// the pools pane counts.
export interface PoolGroup {
  pool: PoolDescriptorDto;
  entries: PoolEntryDto[];
}

// One type with all of its pools and the entry fields it declares. The fields
// drive the entry editor, so a new pooled type needs no UI change.
export interface PoolTypeGroup {
  typeName: string;
  fields: PoolEntryFieldDto[];
  pools: PoolGroup[];
}

async function loadPoolGroups(
  roster: ReturnType<typeof useHubs>["roster"],
  typeName: string,
): Promise<PoolGroup[]> {
  const pools = await roster.invoke<PoolDescriptorDto[]>("GetPools", typeName);
  return Promise.all(
    pools.map(async (pool) => ({
      pool,
      entries: await roster.invoke<PoolEntryDto[]>("GetPoolEntries", pool.id),
    })),
  );
}

// The types that can hold pools. The creation flow picks from these, so a type
// that gains pool support appears with no UI change.
export function usePoolTypes() {
  const { roster } = useHubs();

  return useQuery<PoolTypeSummaryDto[]>({
    queryKey: queryKeys.poolTypes(),
    queryFn: () => roster.invoke<PoolTypeSummaryDto[]>("GetPoolTypes"),
  });
}

// Every pool of one type, with entries. The config form's pool picker reads
// here to group its options by pool.
export function usePoolGroups(typeName: string) {
  const { roster } = useHubs();

  return useQuery<PoolGroup[]>({
    queryKey: queryKeys.poolGroups(typeName),
    queryFn: () => loadPoolGroups(roster, typeName),
  });
}

// Every pool across every pool-eligible type, grouped by type. The pools pane
// reads here: it lists all pools, not one type's.
export function usePoolsByType() {
  const { roster } = useHubs();

  return useQuery<PoolTypeGroup[]>({
    queryKey: queryKeys.poolsRoot(),
    queryFn: async () => {
      const types = await roster.invoke<PoolTypeSummaryDto[]>("GetPoolTypes");
      return Promise.all(
        types.map(async (type) => ({
          typeName: type.typeName,
          fields: type.fields,
          pools: await loadPoolGroups(roster, type.typeName),
        })),
      );
    },
  });
}
