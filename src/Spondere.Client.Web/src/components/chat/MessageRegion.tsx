import type { ReactNode } from "react";

// Message region: the fixed-width content area of a message (bubble content +
// any thinking traces). Constrains width independent of the pane - a max-width,
// not a percentage.
export function MessageRegion({ children }: { children: ReactNode }) {
  return <div className="chat-message-region">{children}</div>;
}
