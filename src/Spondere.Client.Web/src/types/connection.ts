// Browser-to-client hub link state, tracked on the entity connection.
// "Server connection" in the UI - the browser never reaches the server directly.
export type ConnectionState =
  | "Connecting"
  | "Connected"
  | "Reconnecting"
  | "Disconnected";
