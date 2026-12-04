import { memo, useState } from "react";
import { ToolCallChip } from "./ToolCallChip";
import type { CollectionItem } from "../../types/projections";
import { seqOf } from "../../domain/timelineModel";

interface ToolCallChipGroupProps {
  items: CollectionItem[];
}

// The items array is rebuilt by groupToolCalls on every ChatView render, so a
// shallow comparison always sees a new reference and re-renders the group.
// Comparing the items themselves is the identity that matters: a delta that
// touches no tool call leaves every item reference in place, and a delta that
// updates one replaces that item with a new object. Seq alone cannot carry
// this: an item keeps its creation seq when the completion event updates it.
function sameToolCalls(
  prev: ToolCallChipGroupProps,
  next: ToolCallChipGroupProps,
): boolean {
  if (prev.items.length !== next.items.length) return false;
  for (let i = 0; i < prev.items.length; i++) {
    if (prev.items[i] !== next.items[i]) return false;
  }
  return true;
}

// A run of tool calls from one inference pass, laid out as wrapping rows.
// When one chip is expanded the row breaks around it: the chips before it
// stay in a row above, the expanded chip takes a full row, the chips after
// wrap into a row below. At most one chip is expanded at a time.
export const ToolCallChipGroup = memo(function ToolCallChipGroup({
  items,
}: ToolCallChipGroupProps) {
  const [expandedId, setExpandedId] = useState<string | null>(null);

  const idOf = (item: CollectionItem) => String(seqOf(item));
  const expandedIndex = items.findIndex((item) => idOf(item) === expandedId);

  if (expandedIndex === -1) {
    return (
      <div className="tool-call-row">
        {items.map((item) => (
          <ToolCallChip
            key={idOf(item)}
            item={item}
            open={false}
            onOpenChange={(open) => setExpandedId(open ? idOf(item) : null)}
          />
        ))}
      </div>
    );
  }

  const before = items.slice(0, expandedIndex);
  const expanded = items[expandedIndex];
  const after = items.slice(expandedIndex + 1);

  return (
    <div className="tool-call-stack">
      {before.length > 0 && (
        <div className="tool-call-row">
          {before.map((item) => (
            <ToolCallChip
              key={idOf(item)}
              item={item}
              open={false}
              onOpenChange={(open) => setExpandedId(open ? idOf(item) : null)}
            />
          ))}
        </div>
      )}
      <ToolCallChip
        item={expanded}
        open
        onOpenChange={(open) => setExpandedId(open ? idOf(expanded) : null)}
      />
      {after.length > 0 && (
        <div className="tool-call-row">
          {after.map((item) => (
            <ToolCallChip
              key={idOf(item)}
              item={item}
              open={false}
              onOpenChange={(open) => setExpandedId(open ? idOf(item) : null)}
            />
          ))}
        </div>
      )}
    </div>
  );
}, sameToolCalls);
