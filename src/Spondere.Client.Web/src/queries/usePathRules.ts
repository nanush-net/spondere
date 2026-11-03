import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { PathRule } from "../types/entities";

// A project's filesystem rules, read from the client's policy folder through the
// projects hub. The policy folder is a protected zone: the browser never touches
// it, and every write goes back through the same hub method.
export function usePathRules(projectId: string) {
  const { projects } = useHubs();

  return useQuery<PathRule[]>({
    queryKey: queryKeys.pathRules(projectId),
    queryFn: async () => await projects.invoke("GetPathRules", projectId),
  });
}
