import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { createHub } from "./createHub";

// Creates the ProjectsHub connection. The projects hub pushes nothing, so the
// connection carries no push handlers: its calls answer the caller directly.
export function createProjectsConnection(queryClient: QueryClient): HubConnection {
  return createHub("/hubs/projects", queryClient);
}
