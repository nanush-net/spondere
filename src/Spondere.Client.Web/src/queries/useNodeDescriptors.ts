import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { NodeDescriptorDto, NodeDescriptorListDto } from "../types/editor";

// All registered node descriptors via EditorHub.GetNodeDescriptors. The canvas
// palette and the canvas node rendering read from here. The set is fixed for the
// lifetime of the client process, so the query never goes stale (all
// client-process data flows through TanStack Query).
export function useNodeDescriptors() {
  const { editor } = useHubs();

  return useQuery<NodeDescriptorDto[]>({
    queryKey: queryKeys.nodeDescriptors(),
    queryFn: async () => {
      const result = await editor.invoke<NodeDescriptorListDto>("GetNodeDescriptors");
      return result.descriptors;
    },
  });
}
