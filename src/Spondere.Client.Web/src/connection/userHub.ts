import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { createHub } from "./createHub";

// Creates the UserHub connection. The hub pushes nothing; its calls answer
// the caller directly.
export function createUserConnection(queryClient: QueryClient): HubConnection {
  return createHub("/hubs/user", queryClient);
}
