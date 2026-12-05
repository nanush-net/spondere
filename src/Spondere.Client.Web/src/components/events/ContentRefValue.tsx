import { useResolveContent } from "../../queries/useResolveContent";
import { HoverCard } from "../ui/HoverCard";
import { truncateId } from "../../lib/truncateId";
import { contentDataUrl } from "../../lib/content";
import type { ContentPart } from "../../types/content";

// One content part, with the content it names on hover. A component of its own
// because useResolveContent is a hook, and hooks cannot be called inside a
// loop. The reference is resolved on demand rather than pinned: content is
// immutable, so a miss refetches it once and never again. An image part shows
// the image; anything else shows the text in a `<pre>`.
//
// The full reference is shown inside the card rather than as a second hover
// surface. Two popups on one target cannot be positioned against each other, and
// the one that opened over the card covered the content it was meant to explain.
export function ContentRefValue({ part }: { part: ContentPart }) {
  const { data, isError } = useResolveContent(part.contentRef, part.mediaType);

  return (
    <HoverCard
      side="right"
      content={
        <div className="event-content-preview">
          {isError ? (
            <span className="event-content-note">Content not available.</span>
          ) : data == null ? (
            <span className="event-content-note">Loading…</span>
          ) : part.mediaType === "Image" ? (
            <img
              className="event-content-image"
              src={contentDataUrl(part, data.data)}
              alt={part.fileName ?? "Attached image"}
            />
          ) : part.mediaType === "Text" ? (
            <pre className="event-content-text">{data.data}</pre>
          ) : (
            <span className="event-content-note">
              {part.fileName ?? `Attached ${part.fileFormat ?? part.mediaType.toLowerCase()} file`}
            </span>
          )}
          <div className="event-content-ref-full">{part.contentRef}</div>
        </div>
      }
    >
      <span className="event-content-ref">{truncateId(part.contentRef)}</span>
    </HoverCard>
  );
}
