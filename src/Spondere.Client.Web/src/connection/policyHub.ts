import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { createHub } from "./createHub";

// Creates the PolicyHub connection. The policy hub pushes nothing, so the
// connection carries no push handlers: its calls answer the caller directly.
export function createPolicyConnection(queryClient: QueryClient): HubConnection {
  return createHub("/hubs/policy", queryClient);
}
