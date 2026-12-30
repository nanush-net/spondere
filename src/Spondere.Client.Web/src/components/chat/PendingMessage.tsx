import { MessageTitle } from "./MessageTitle";
import { MessageRegion } from "./MessageRegion";
import { MarkdownContent } from "./MarkdownContent";
import { FileNameChip } from "./FileNameChip";
import { fileName } from "../../lib/fileName";
import type { PendingSend } from "./pendingSend";

// A user message that was fired but has not come back through the projection
// yet. Rendered exactly where the confirmed message will land, with the same
// title and bubble shape, so the swap when the real item arrives is a no-op
// visually. The blinking caret marks it as not-yet-confirmed; it is removed
// once the projection's user_messages delta arrives, or when the fire fails.
export function PendingMessage({ pending }: { pending: PendingSend }) {
  return (
    <div className="chat-message chat-message--user chat-message--pending">
      <MessageTitle name="You" timestamp={pending.startedAt} />
      <MessageRegion>
        <div className="chat-message-bubble">
          {pending.text.length > 0 && <MarkdownContent text={pending.text} streaming={false} />}
          {pending.attachments.length > 0 && (
            <span className="chat-pending-files">
              {pending.attachments.map((attachment) => (
                <FileNameChip key={attachment.path} name={fileName(attachment.path)} />
              ))}
            </span>
          )}
          <span className="chat-streaming-cursor" aria-hidden="true" />
        </div>
      </MessageRegion>
    </div>
  );
}
