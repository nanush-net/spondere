import { useEditorStore } from "../../store/editorStore";
import { Tooltip } from "../ui/Tooltip";

// "Archetype Validated" badge in the editor header. Reads the editor document's
// lastValidatedHash (the single source of the validated state). Any structural
// mutation clears it (the badge goes stale on the next edit, D-UI-030); position,
// display-name, and config edits do not - none of them is in the graph hash.
// The hover hint (shared Tooltip) carries the hash for reference; the visible
// label stays the plain validated state.
export function ValidationBadge({ editorKey }: { editorKey: string }) {
  const hash = useEditorStore((s) => s.editors[editorKey]?.lastValidatedHash ?? null);
  if (!hash) return null;

  return (
    <Tooltip content={`Validated ${hash}`}>
      <span className="validation-badge">Archetype Validated</span>
    </Tooltip>
  );
}
