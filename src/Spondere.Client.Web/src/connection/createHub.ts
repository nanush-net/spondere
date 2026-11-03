import { HubConnectionBuilder, type HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { currentSessionToken } from "../store/authStore";

interface HubCallbacks {
  onReconnecting?: () => void;
  onReconnected?: () => void;
  onClose?: () => void;
}

// Create a SignalR hub connection with the standard reconnect policy. The
// backoff array and the reconnected refetch are shared so the seven
// connections cannot drift. Connection-state writes live in the callbacks, not
// here: the state key is global and single-writer, so only the connection that
// owns it passes a callback. All three default to no-ops.
const RECONNECT_BACKOFF = [0, 2000, 5000, 10000, 30000];

export function createHub(
  url: string,
  queryClient: QueryClient,
  callbacks: HubCallbacks = {},
): HubConnection {
  const connection = new HubConnectionBuilder()
    // The session token rides the handshake. SignalR puts it on the query string
    // for a WebSocket, because a handshake cannot set request headers; the client
    // process reads it from there. Read at connect time, so a reconnect after a
    // re-login picks up the new token.
    .withUrl(url, { accessTokenFactory: () => currentSessionToken() ?? "" })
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
