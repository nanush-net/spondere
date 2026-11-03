import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { createHub } from "./createHub";

// Creates the PoolHub connection. The pool hub pushes nothing, so the
// connection carries no push handlers: its calls answer the caller directly.
export function createPoolConnection(queryClient: QueryClient): HubConnection {
  return createHub("/hubs/pool", queryClient);
}
