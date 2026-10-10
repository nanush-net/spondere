import { HubConnectionBuilder, type HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";

interface HubCallbacks {
  onReconnecting?: () => void;
  onReconnected?: () => void;
  onClose?: () => void;
}

// Create a SignalR hub connection with the standard reconnect policy. The
// backoff array and the reconnected refetch are shared so the two hubs cannot
// drift. Connection-state writes live in the callbacks, not here: the state
// key is global and single-writer, so only the hub that owns it passes a
// callback. Both default to no-ops.
const RECONNECT_BACKOFF = [0, 2000, 5000, 10000, 30000];

export function createHub(
  url: string,
  queryClient: QueryClient,
  callbacks: HubCallbacks = {},
): HubConnection {
  const connection = new HubConnectionBuilder()
    .withUrl(url)
    .withAutomaticReconnect(RECONNECT_BACKOFF)
    .build();

  connection.onreconnecting(() => {
    callbacks.onReconnecting?.();
  });

  connection.onreconnected(() => {
    queryClient.invalidateQueries();
    callbacks.onReconnected?.();
  });

  connection.onclose(() => {
    callbacks.onClose?.();
  });

  return connection;
}
