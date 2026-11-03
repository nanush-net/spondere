import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { createHub } from "./createHub";

// Creates the EditorHub connection. The editor hub pushes nothing, so the
// connection carries no push handlers: its calls answer the caller directly.
export function createEditorConnection(queryClient: QueryClient): HubConnection {
  return createHub("/hubs/editor", queryClient);
}
