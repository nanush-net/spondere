import { useState } from "react";
import { useHubs } from "../../connection/HubContext";

interface EditableStreamNameProps {
  streamId: string;
  name: string;
  className?: string;
  onActivate?: () => void;
}

// In-place editable stream name (D-UI-052) - the shared primitive for every
// surface that shows a stream name. Double-click enters edit, Enter commits,
// Escape cancels, blur commits. On commit it calls RosterHub.RenameStream; the
// roster cache (and every surface reading it) updates from the StreamRenamed
// push. The displayed name is the live name passed in - never local state - so
// the field never diverges from the source of truth.
//
// onActivate (optional) is the single-click action the surrounding surface owns
// (e.g. the roster opens the stream on click); the header leaves it undefined.
export function EditableStreamName({ streamId, name, className, onActivate }: EditableStreamNameProps) {
  const { roster } = useHubs();
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState(name);

  const beginEdit = () => {
    setDraft(name);
    setEditing(true);
  };

  const commit = async () => {
    setEditing(false);
    const trimmed = draft.trim();
    if (trimmed.length === 0 || trimmed === name) return;
    await roster.invoke("RenameStream", streamId, trimmed);
  };

  const cancel = () => {
    setEditing(false);
    setDraft(name);
  };

  if (editing) {
    return (
      <input
        className="stream-name-input"
        value={draft}
        autoFocus
        onChange={(e) => setDraft(e.target.value)}
        onBlur={commit}
        onKeyDown={(e) => {
          if (e.key === "Enter") void commit();
          else if (e.key === "Escape") cancel();
        }}
      />
    );
  }

  return (
    <span className={className} onClick={onActivate} onDoubleClick={beginEdit}>
      {name}
    </span>
  );
}
