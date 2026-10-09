import { useMemo, useState } from "react";
import { Tooltip } from "../ui/Tooltip";
import { useNodeDescriptors } from "../../queries/useNodeDescriptors";
import type { NodeDescriptorDto } from "../../types/wire";

interface NodePaletteProps {
  visible: boolean;
  // Reports the type being dragged so the canvas drop target knows what is in
  // flight. The card also sets the drag payload (dataTransfer) itself.
  onDragStart: (nodeType: string) => void;
}

// Docked node palette (D-UI-016). Lists the registered node types grouped by
// category, filtered by a substring search. Each card is draggable onto the
// canvas; the drop creates a node at the cursor. Toggled from the editor header.
export function NodePalette({ visible, onDragStart }: NodePaletteProps) {
  const { data: descriptors, isLoading } = useNodeDescriptors();
  const [search, setSearch] = useState("");

  // Group by category, filtered by the search term. Only categories with at
  // least one match are shown.
  const categories = useMemo(() => {
    const term = search.trim().toLowerCase();
    const matching = (descriptors ?? []).filter(
      (d) => term.length === 0 || d.nodeType.toLowerCase().includes(term),
    );

    const grouped = new Map<string, NodeDescriptorDto[]>();
    for (const descriptor of matching) {
      const bucket = grouped.get(descriptor.category);
      if (bucket) bucket.push(descriptor);
      else grouped.set(descriptor.category, [descriptor]);
    }
    return [...grouped.entries()];
  }, [descriptors, search]);

  if (!visible) return null;

  return (
    <div className="node-palette">
      <input
        className="node-palette__search"
        placeholder="Search nodes"
        value={search}
        onChange={(e) => setSearch(e.target.value)}
      />
      <div className="node-palette__list">
        {isLoading && <span className="node-palette__empty">Loading…</span>}
        {!isLoading && categories.length === 0 && (
          <span className="node-palette__empty">No matching nodes.</span>
        )}
        {categories.map(([category, descriptors]) => (
          <div className="node-palette__category" key={category}>
            <span className="node-palette__category-name">{category}</span>
            {descriptors.map((descriptor) => (
              <NodePaletteEntry
                key={descriptor.nodeType}
                descriptor={descriptor}
                onDragStart={onDragStart}
              />
            ))}
          </div>
        ))}
      </div>
    </div>
  );
}

// The entry shows the bare name, not the namespaced type. `Spondere.Demo.ChatEntry`
// reads as `ChatEntry`. The full type stays the drag payload.
function shortName(nodeType: string): string {
  const dot = nodeType.lastIndexOf(".");
  return dot === -1 ? nodeType : nodeType.slice(dot + 1);
}

// One draggable node type - a plain label, not a card (the list grows large;
// chrome per entry would be noise). The drag payload is the node type name
// under the canvas's own MIME type, so a drop from outside the palette is
// ignored. The author-supplied description is the hover tooltip.
function NodePaletteEntry({
  descriptor,
  onDragStart,
}: {
  descriptor: NodeDescriptorDto;
  onDragStart: (nodeType: string) => void;
}) {
  return (
    <Tooltip content={descriptor.description} side="right">
      <span
        className="node-palette__entry"
        draggable
        onDragStart={(e) => {
          e.dataTransfer.setData("application/spondere", descriptor.nodeType);
          e.dataTransfer.effectAllowed = "move";
          onDragStart(descriptor.nodeType);
        }}
      >
        {shortName(descriptor.nodeType)}
      </span>
    </Tooltip>
  );
}
