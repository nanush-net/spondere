import { useEffect, useRef, useState } from "react";
import { Tooltip } from "./Tooltip";

interface EditableNameProps {
  value: string;
  onCommit: (next: string) => void;
  className?: string;
  onActivate?: () => void;
  // Hover hint on the display form, shown through the shared Tooltip. Absent ->
  // no hint (the name is still double-click editable).
  tooltip?: string;
  // When true, committing an empty value is allowed and handed to onCommit
  // (callers interpret it - e.g. a node reverts to its type name). When false
  // (default), an empty commit cancels: a nameless entity is not meaningful.
  allowEmpty?: boolean;
  // Increment to enter edit mode from outside (e.g. a context-menu Rename). A
  // token already > 0 on mount also enters edit mode.
  editRequestToken?: number;
}

// In-place editable name (D-UI-052, amended) - the shared primitive for every
// surface that shows a name: stream, node, archetype, instance. Double-click
// enters edit, Enter commits, Escape cancels, blur commits. The caller owns what
// a commit means (a hub call, an editor-store mutation); this owns only the edit
// mechanics.
//
// The displayed name is the live `value` passed in - never local state - so the
// field never diverges from the source of truth. The draft is local only while
// editing. Hovering the display form tints it with the info hue (the app's
// affordance color) so it reads as editable; the optional `tooltip` rides the
// shared Tooltip primitive. onActivate (optional) is the single-click action the
// surrounding surface owns (e.g. the roster opens the stream on click).
export function EditableName({
  value,
  onCommit,
  className,
  onActivate,
  tooltip,
  allowEmpty = false,
  editRequestToken = 0,
}: EditableNameProps) {
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState(value);
  const lastTokenRef = useRef(editRequestToken > 0 ? editRequestToken - 1 : 0);

  const beginEdit = () => {
    setDraft(value);
    setEditing(true);
  };

  // External request to enter edit mode (context-menu Rename). A token already
  // > 0 on mount (the surface opened straight into rename) also enters.
  useEffect(() => {
    if (editRequestToken > lastTokenRef.current) {
      lastTokenRef.current = editRequestToken;
      beginEdit();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [editRequestToken]);

  const commit = () => {
    setEditing(false);
    const trimmed = draft.trim();
    if (trimmed === value) return;
    if (trimmed.length === 0 && !allowEmpty) return;
    onCommit(trimmed);
  };

  const cancel = () => {
    setEditing(false);
    setDraft(value);
  };

  if (editing) {
    return (
      <input
        // "nodrag" keeps React Flow from starting a node drag on mousedown; it
        // has no effect outside the canvas.
        className="editable-name-input nodrag"
        value={draft}
        autoFocus
        onChange={(e) => setDraft(e.target.value)}
        onBlur={commit}
        onKeyDown={(e) => {
          if (e.key === "Enter") commit();
          else if (e.key === "Escape") cancel();
        }}
      />
    );
  }

  const display = (
    <span
      className={className ? `editable-name ${className}` : "editable-name"}
      onClick={onActivate}
      onDoubleClick={beginEdit}
    >
      {value}
    </span>
  );

  return tooltip ? <Tooltip content={tooltip}>{display}</Tooltip> : display;
}
