// A send that has been fired but whose user message has not come back through
// the projection yet. The chat view renders it as a pending bubble until the
// server's user_messages delta lands (or the fire fails and it is rolled
// back). Kept as a plain value object so it can live in component state.

export interface PendingSendAttachment {
  path: string;
}

export interface PendingSend {
  // Local identity only; unique within this page for the lifetime of the
  // pending entry. Never sent to the server and never persisted.
  id: string;
  text: string;
  attachments: PendingSendAttachment[];
  // ISO-8601, used only for the title's time.
  startedAt: string;
}

let nextPendingId = 1;

export function newPendingSendId(): string {
  return `pending-${Date.now()}-${nextPendingId++}`;
}
