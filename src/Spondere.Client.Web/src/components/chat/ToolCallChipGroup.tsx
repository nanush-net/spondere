import { useState } from "react";
import { ToolCallChip } from "./ToolCallChip";
import type { CollectionItem } from "../../types/projections";
import { seqOf } from "../../domain/timelineModel";

interface ToolCallChipGroupProps {
  items: CollectionItem[];
}

// A run of tool calls from one inference pass, laid out as wrapping rows.
// When one chip is expanded the row breaks around it: the chips before it
// stay in a row above, the expanded chip takes a full row, the chips after
// wrap into a row below. At most one chip is expanded at a time.
export function ToolCallChipGroup({ items }: ToolCallChipGroupProps) {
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
}
