import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { ProjectionDto } from "../types/projections";

// All registered projections via EditorHub.GetProjections, each with the
// controls it declares. The editor's association surface reads from here to
// offer what can be associated and which controls a projection exposes. The set
// is fixed for the lifetime of the client process, so the query never goes
// stale (all client-process data flows through TanStack Query).
export function useProjections() {
  const { editor } = useHubs();

  return useQuery<ProjectionDto[]>({
    queryKey: queryKeys.registeredProjections(),
    queryFn: async () => await editor.invoke<ProjectionDto[]>("GetProjections"),
  });
}
