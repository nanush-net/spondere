import { useResolveContent } from "../../queries/useResolveContent";
import type { ContentPart } from "../../types/content";

interface ToolCallImageThumbProps {
  part: ContentPart;
}

// The image of an image tool result, rendered inline in the expanded chip.
// Mounts only while the chip is open (Radix unmounts closed content), so the
// bytes are fetched on first expand and served from the content cache after.
export function ToolCallImageThumb({ part }: ToolCallImageThumbProps) {
  const { data, isError } = useResolveContent(part.contentRef, part.mediaType);

  if (isError) return <span className="tool-call-empty">Image unavailable.</span>;
  if (!data) return <span className="tool-call-empty">Loading image&hellip;</span>;

  return (
    <img
      className="tool-call-image"
      src={`data:${mimeType(part)};base64,${data.data}`}
      alt={part.fileName ?? "Image result"}
    />
  );
}

function mimeType(part: ContentPart): string {
  const format = (part.fileFormat ?? "png").toLowerCase();
  return `image/${format === "jpg" ? "jpeg" : format}`;
}
