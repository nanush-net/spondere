import { useResolveContent } from "../../queries/useResolveContent";
import { MarkdownContent } from "./MarkdownContent";
import type { CollectionItem } from "../../types/wire";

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
export function MessageBubble({ item, kind }: MessageBubbleProps) {
  const status = item.fields["status"] as string | undefined;
  const contentRef = (item.fields["content_ref"] as string | null) ?? null;
  const liveContent = (item.fields["live_content"] as string) ?? "";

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
      <MarkdownContent text={text} />
      {isStreaming && <span className="chat-streaming-cursor" />}
    </div>
  );
}
