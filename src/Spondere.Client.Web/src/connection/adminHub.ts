import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { createHub } from "./createHub";

// Creates the AdminHub connection. The hub pushes nothing; its calls answer
// the caller directly.
export function createAdminConnection(queryClient: QueryClient): HubConnection {
  return createHub("/hubs/admin", queryClient);
}
