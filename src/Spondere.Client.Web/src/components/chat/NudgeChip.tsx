import { CollapsibleChip } from "../ui/CollapsibleChip";
import { MessageBubble } from "./MessageBubble";
import type { CollectionItem } from "../../types/projections";

interface NudgeChipProps {
  item: CollectionItem;
}

// The chip renders an instruction the author injected, shown as a collapsible
// marker rather than as a user turn. The chip is closed by default; the body
// shows the instruction text the model received.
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
