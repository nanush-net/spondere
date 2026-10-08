import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { NodeDescriptorDto, NodeDescriptorListDto } from "../types/wire";

// All registered node descriptors via RosterHub.GetNodeDescriptors. The canvas
// palette and the canvas node rendering read from here. The set is fixed for the
// lifetime of the client process, so the query never goes stale (D-UI-049: all
// client-process data through TanStack Query).
export function useNodeDescriptors() {
  const { roster } = useHubs();

  return useQuery<NodeDescriptorDto[]>({
    queryKey: queryKeys.nodeDescriptors(),
    queryFn: async () => {
      const result = await roster.invoke<NodeDescriptorListDto>("GetNodeDescriptors");
      return result.descriptors;
    },
    staleTime: Infinity,
  });
}
