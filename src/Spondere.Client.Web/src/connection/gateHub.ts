import type { HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { createHub } from "./createHub";
import { addGateHold, clearGateHold } from "../queries/useStreamHold";
import type { GateHold } from "../types/gate";

// Creates the GateHub connection. Sets up the push handlers that keep the
// pending-holds cache and the stream status pills current. Global scope - a
// hold can arrive for a stream whose viewport is not open, and every
// connected browser sees it.
//
// Push wiring (set up once, not per-component):
//   "GateHold" (hold) -> store the hold under its stream id and mark the
//     stream's status pill Held
//   "GateHoldResolved" (requestId) -> drop the hold, restore the pill's
//     previous status
export function createGateConnection(queryClient: QueryClient): HubConnection {
  const connection = createHub("/hubs/gate", queryClient);

  connection.on("GateHold", (hold: GateHold) => {
    addGateHold(queryClient, hold);
  });

  connection.on("GateHoldResolved", (requestId: string) => {
    clearGateHold(queryClient, requestId);
  });

  return connection;
}
