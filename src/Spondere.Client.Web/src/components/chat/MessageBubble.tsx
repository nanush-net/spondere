import { memo } from "react";
import { useResolveContent } from "../../queries/useResolveContent";
import { MarkdownContent } from "./MarkdownContent";
import type { CollectionItem } from "../../types/projections";
import { readStringField } from "../../types/fieldAccess";

interface MessageBubbleProps {
  item: CollectionItem;
  kind: "user" | "assistant";
}

// Renders one message's content bubble. Content source depends on status:
//   Streaming - live_content from state (growing string)
//   Final     - resolved content_ref
//   Aborted/Failed - content_ref if set (persisted partial), else live_content
//   user      - always content_ref (user messages are always final)
// A per-message component is required because useResolveContent is a hook -
// hooks cannot be called conditionally or in a loop.
//
// Memoized on its props: a delta push reuses the item references it did not
// change, so only the message that changed re-renders. The memo does not block
// re-renders caused by the component's own hooks, such as content resolving.
export const MessageBubble = memo(function MessageBubble({ item, kind }: MessageBubbleProps) {
  const status = readStringField(item, "status") ?? undefined;
  const contentRef = readStringField(item, "content_ref") ?? null;
  const liveContent = readStringField(item, "live_content") ?? "";

  // User messages are always final: resolve content_ref. Assistant messages
  // that are Final or carry a persisted partial ref also resolve it.
  const shouldResolve =
    kind === "user" || (contentRef !== null && status !== "Streaming");
  const { data: resolved } = useResolveContent(shouldResolve ? contentRef : null);

  const isStreaming = kind === "assistant" && status === "Streaming";
  const text = isStreaming ? liveContent : (resolved ?? liveContent);

  const label =
    status === "Aborted" || status === "Failed" ? status : undefined;

  return (
    <div className="chat-message-bubble">
      {label && <span className="chat-message-label">{label}</span>}
      <MarkdownContent text={text} streaming={isStreaming} />
      {isStreaming && <span className="chat-streaming-cursor" />}
    </div>
  );
});
