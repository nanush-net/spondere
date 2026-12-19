import { CollapsibleChip } from "../ui/CollapsibleChip";
import { MessageBubble } from "./MessageBubble";
import { ThinkingTrace } from "./ThinkingTrace";
import { ToolCallChipGroup } from "./ToolCallChipGroup";
import type { CollectionItem } from "../../types/projections";
import { seqOf, itemUsage, type AssistantStep } from "../../domain/timelineModel";
import { formatUsage } from "../../lib/formatTokens";

interface CompactionChipProps {
  item: CollectionItem;
  // The pass's thinking traces and tool calls, folded into the chip in seq
  // order by the timeline model.
  subSteps: AssistantStep[];
}

// The compaction pass as a collapsible chip titled "🗜️ Compaction": the pass's
// summary streams into the body like a message, its thinking traces and tool
// calls fold in as sub-chips, and the provider-reported usage sits in the
// header. Rendered in place of a message bubble wherever a compaction-kind
// content step appears. Closed by default; the summary is a detail the user
// opens on demand, not the reply they asked for.
export function CompactionChip({ item, subSteps }: CompactionChipProps) {
  const usage = itemUsage(item);
  const thinking = subSteps.filter((step) => step.kind === "thinking");
  const toolCalls = subSteps
    .filter((step) => step.kind === "tool_call")
    .map((step) => step.item);

  return (
    <CollapsibleChip
      className="compaction-chip"
      header={
        <>
          <span className="emoji">🗜️ </span>
          <span className="compaction-chip-title">Compaction</span>
          {usage && <span className="compaction-chip-usage">{formatUsage(usage)}</span>}
        </>
      }
    >
      <div className="compaction-chip-body">
        {thinking.map((step) => (
          <ThinkingTrace key={`thinking-${seqOf(step.item)}`} item={step.item} />
        ))}
        <MessageBubble item={item} kind="assistant" />
        {toolCalls.length > 0 && <ToolCallChipGroup items={toolCalls} />}
      </div>
    </CollapsibleChip>
  );
}
