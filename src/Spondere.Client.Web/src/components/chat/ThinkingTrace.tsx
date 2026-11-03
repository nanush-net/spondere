import { CollapsibleChip } from "../ui/CollapsibleChip";
import { MessageBubble } from "./MessageBubble";
import type { CollectionItem } from "../../types/projections";

interface ThinkingTraceProps {
  item: CollectionItem;
}

// A single thinking trace as a collapsible chip. Rendered inline in the run
// timeline where the trace occurs (thinking -> content -> ...).
export function ThinkingTrace({ item }: ThinkingTraceProps) {
  return (
    <CollapsibleChip
      className="thinking-trace"
      header={
        <div>
            <span className="emoji">💭 </span>
            <span className="thinking-trace-title">Thinking</span>
        </div>}
    >
      <MessageBubble item={item} kind="assistant" />
    </CollapsibleChip>
  );
}
