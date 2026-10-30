import { useResolveContent } from "../../queries/useResolveContent";
import { HoverCard } from "../ui/HoverCard";
import { truncateId } from "../../lib/truncateId";

// One content reference, with the content it names on hover. A component of its
// own because useResolveContent is a hook, and hooks cannot be called inside a
// loop. The reference is resolved on demand rather than pinned: content is
// immutable, so a miss refetches it once and never again.
//
// The full reference is shown inside the card rather than as a second hover
// surface. Two popups on one target cannot be positioned against each other, and
// the one that opened over the card covered the content it was meant to explain.
export function ContentRefValue({ contentRef }: { contentRef: string }) {
  const { data: content, isError } = useResolveContent(contentRef);

  return (
    <HoverCard
      side="right"
      content={
        <div className="event-content-preview">
          {isError ? (
            <span className="event-content-note">Content not available.</span>
          ) : content == null ? (
            <span className="event-content-note">Loading…</span>
          ) : (
            <pre className="event-content-text">{content}</pre>
          )}
          <div className="event-content-ref-full">{contentRef}</div>
        </div>
      }
    >
      <span className="event-content-ref">{truncateId(contentRef)}</span>
    </HoverCard>
  );
}
