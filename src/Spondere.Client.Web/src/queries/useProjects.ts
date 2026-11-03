import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Project } from "../types/entities";

// Every project, via EntityHub.ListProjects. One list serves the projects pane,
// the new-stream modal's select, and the stream viewport's project badge - the
// roster and the projects surfaces read the same cache entry.
export function useProjects() {
  const { entity } = useHubs();

  return useQuery<Project[]>({
    queryKey: queryKeys.projects(),
    queryFn: async () => await entity.invoke("ListProjects"),
  });
}
