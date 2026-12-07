import { memo } from "react";
import { FileText } from "lucide-react";
import { useResolveContent } from "../../queries/useResolveContent";
import { MarkdownContent } from "./MarkdownContent";
import { Chip } from "../ui/Chip";
import type { CollectionItem } from "../../types/projections";
import { readStringField, readContentParts } from "../../types/fieldAccess";
import type { ContentPart } from "../../types/content";
import { contentDataUrl } from "../../lib/content";

interface MessageBubbleProps {
  item: CollectionItem;
  kind: "user" | "assistant";
}

// Renders one message's content bubble. Content source depends on status:
//   Streaming - live_content from state (growing string)
//   Final     - the content array on the item, one part at a time
//   Aborted/Failed - the content array if set (persisted partial), else live_content
//   user      - always the content array (user messages are always final)
// A per-message component is required because useResolveContent is a hook -
// hooks cannot be called conditionally or in a loop; each part resolves in its
// own ContentPartView for the same reason.
//
// Memoized on its props: a delta push reuses the item references it did not
// change, so only the message that changed re-renders. The memo does not block
// re-renders caused by the component's own hooks, such as content resolving.
export const MessageBubble = memo(function MessageBubble({ item, kind }: MessageBubbleProps) {
  const status = readStringField(item, "status") ?? undefined;
  const liveContent = readStringField(item, "live_content") ?? "";
  const parts = readContentParts(item, "content_infos");

  const isStreaming = kind === "assistant" && status === "Streaming";
  const label =
    status === "Aborted" || status === "Failed" ? status : undefined;

  return (
    <div className="chat-message-bubble">
      {label && <span className="chat-message-label">{label}</span>}
      {isStreaming ? (
        <MarkdownContent text={liveContent} streaming={true} />
      ) : parts.length > 0 ? (
        parts.map((part, index) => <ContentPartView key={`${part.contentRef}-${index}`} part={part} />)
      ) : (
        <MarkdownContent text={liveContent} streaming={false} />
      )}
      {isStreaming && <span className="chat-streaming-cursor" />}
    </div>
  );
});

// One part of a message's content. A text part that carries a file name renders
// as a static file chip; a text part without one is the typed message and
// renders as markdown. Images render inline; anything else as a labelled line.
function ContentPartView({ part }: { part: ContentPart }) {
  if (part.mediaType === "Text" && part.fileName) {
    return (
      <Chip className="chip--inline">
        <span className="chip-header">
          <FileText size={14} aria-hidden="true" />
          <span className="chip-header-content">{part.fileName}</span>
        </span>
      </Chip>
    );
  }
  return <ResolvedPartView part={part} />;
}

// Resolution is a hook, so it lives in its own component rather than behind a
// conditional in ContentPartView.
function ResolvedPartView({ part }: { part: ContentPart }) {
  const { data, isError } = useResolveContent(part.contentRef, part.mediaType);

  if (isError) {
    return <span className="chat-message-note">Content not available.</span>;
  }
  if (!data) return null;

  if (part.mediaType === "Text") {
    return <MarkdownContent text={data.data} />;
  }
  if (part.mediaType === "Image") {
    return (
      <img
        className="chat-message-image"
        src={contentDataUrl(part, data.data)}
        alt={part.fileName ?? "Attached image"}
      />
    );
  }
  return (
    <span className="chat-message-note">
      {part.fileName ?? `${part.mediaType} content`}
    </span>
  );
}
