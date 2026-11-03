import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { Project } from "../types/entities";

// One project, read through the hub. Keyed under the projects root, so a project
// list invalidation refreshes the open detail surfaces too.
export function useProject(projectId: string) {
  const { entity } = useHubs();

  return useQuery<Project | null>({
    queryKey: queryKeys.project(projectId),
    queryFn: async () => await entity.invoke("GetProject", projectId),
  });
}
