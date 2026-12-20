import { CollapsibleChip } from "../ui/CollapsibleChip";
import { MessageBubble } from "./MessageBubble";
import type { CollectionItem } from "../../types/projections";

interface NudgeChipProps {
  item: CollectionItem;
}

// An instruction nudge recorded on the stream as a chip: the instruction the
// author injected, shown as a collapsible marker rather than a user turn.
// Closed by default; the body is the instruction text the model received.
export function NudgeChip({ item }: NudgeChipProps) {
  return (
    <CollapsibleChip
      className="chat-chip"
      header={
        <>
          <span className="emoji">📌 </span>
          <span className="chat-chip-title">Nudge</span>
        </>
      }
    >
      <div className="chat-chip-body">
        <MessageBubble item={item} kind="assistant" />
      </div>
    </CollapsibleChip>
  );
}
