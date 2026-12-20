import { useMemo, useState } from "react";
import { ChevronDown, ChevronRight } from "lucide-react";
import { Tooltip } from "../ui/Tooltip";
import { useNodeDescriptors } from "../../queries/useNodeDescriptors";
import { groupBy } from "../../lib/groupBy";
import { usePanelWidth } from "./usePanelWidth";
import type { NodeDescriptorDto } from "../../types/editor";

interface NodePaletteProps {
  visible: boolean;
  // Reports the type being dragged so the canvas drop target knows what is in
  // flight. The card also sets the drag payload (dataTransfer) itself.
  onDragStart: (nodeType: string) => void;
}

// Docked width bounds. The pane drags by its right edge (the resize handle
// sits on the border, so dragging right grows it).
const PALETTE_DEFAULT_WIDTH = 220;
const PALETTE_MIN_WIDTH = 180;
const PALETTE_MAX_WIDTH = 480;

// Docked node palette. Lists the registered node types grouped by
// category, filtered by a substring search. Each card is draggable onto the
// canvas; the drop creates a node at the cursor. Toggled from the editor header.
//
// Every category folds. The state is a set of collapsed names rather than a map
// of open ones, so a category the registry adds later arrives expanded without
// needing an entry.
export function NodePalette({ visible, onDragStart }: NodePaletteProps) {
  const { data: descriptors, isLoading } = useNodeDescriptors();
  const [search, setSearch] = useState("");
  const [collapsed, setCollapsed] = useState<ReadonlySet<string>>(new Set());
  const { width, startResize } = usePanelWidth(
    PALETTE_DEFAULT_WIDTH,
    PALETTE_MIN_WIDTH,
    PALETTE_MAX_WIDTH,
    "right",
  );

  const toggleCategory = (category: string) =>
    setCollapsed((current) => {
      const next = new Set(current);
      if (next.has(category)) next.delete(category);
      else next.add(category);
      return next;
    });

  // Group by category, filtered by the search term. Only categories with at
  // least one match are shown.
  const categories = useMemo(() => {
    const term = search.trim().toLowerCase();
    const matching = (descriptors ?? []).filter(
      (d) => term.length === 0 || d.nodeType.toLowerCase().includes(term),
    );

    const grouped = groupBy(matching, (descriptor) => descriptor.category);
    return [...grouped.entries()];
  }, [descriptors, search]);

  if (!visible) return null;

  return (
    <div className="node-palette" style={{ width }}>
      <div
        className="node-palette__resize"
        onPointerDown={startResize}
        role="separator"
        aria-orientation="vertical"
        aria-label="Resize node palette"
      />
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
        {categories.map(([category, descriptors]) => {
          const isCollapsed = collapsed.has(category);
          return (
            <div className="node-palette__category" key={category}>
              <button
                type="button"
                className="node-palette__category-name"
                onClick={() => toggleCategory(category)}
                aria-expanded={!isCollapsed}
              >
                <span className="node-palette__category-caret" aria-hidden="true">
                  {isCollapsed ? <ChevronRight size={11} /> : <ChevronDown size={11} />}
                </span>
                {category}
              </button>
              {!isCollapsed &&
                descriptors.map((descriptor) => (
                  <NodePaletteEntry
                    key={descriptor.nodeType}
                    descriptor={descriptor}
                    onDragStart={onDragStart}
                  />
                ))}
            </div>
          );
        })}
      </div>
    </div>
  );
}

// The entry shows the bare name, not the namespaced type. `Spondere.ChatEntry`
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
